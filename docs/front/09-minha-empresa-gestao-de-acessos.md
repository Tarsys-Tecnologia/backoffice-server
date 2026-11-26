# 09 — Minha empresa: gestão de acessos

Fontes: [visão §7.2, §7.8, §8.4](../produto/visao-e-arquitetura.md), [roadmap 005](../produto/roadmap-features.md). Comum: [00 — Referência](00-referencia-comum.md) (§5 erros, §7 OIDC, §8 claims).

## Quando acontece

Um **Administrador** ou **Gerente** abre a área "Minha empresa", em `https://login.tarsys.com.br/minha-empresa` **[Proposta: rota]**, no mesmo front do login e igual para todos os produtos **[Lucas, 26/11]**. Os fronts do CRM e do Bot só põem um link para ela. A área é o cliente OIDC `conta-web`, escopo `backoffice.acessos` (fluxo 01). Colaborador recebe `access_denied`.

## O que cada cargo pode fazer

| Ação | Administrador | Gerente |
|---|---|---|
| Ver acessos | Todos da empresa | Só colaboradores com **pelo menos uma** unidade dele |
| Criar acesso | Administrador, Gerente ou Colaborador | Só **Colaborador**, só com unidades dele |
| Mudar cargo | Sim (não pode rebaixar o último Administrador ativo) | Não |
| Mudar unidades | Todas | Só as dele, dentro da lista do colaborador |
| Liberar produtos (CRM, Bot) | Sim | Sim, para colaboradores dele **[Proposta]** |
| Desativar / reativar | Sim (não pode desativar o último Administrador ativo) | Colaboradores com pelo menos uma unidade dele |
| Senha provisória / reenviar convite | Sim | Colaboradores dele |

A tela usa a claim `cargo` e `unidades` do token ([00 §8](00-referencia-comum.md#8-como-o-front-lê-o-token)) para mostrar ou esconder botões. A API recusa de qualquer jeito.

## Diagrama

```mermaid
sequenceDiagram
    actor A as Administrador / Gerente
    participant ME as Front "Minha empresa" (conta-web)
    participant BO as Backoffice
    actor N as Pessoa nova
    A->>ME: abre /minha-empresa
    ME->>BO: fluxo 01 (conta-web, backoffice.acessos)
    ME->>BO: GET /api/v1/empresa (unidades e produtos)
    ME->>BO: GET /api/v1/acessos
    A->>ME: Novo acesso
    ME->>BO: POST /api/v1/acessos
    alt com e-mail
        BO->>N: convite (fluxo 04)
    else sem e-mail
        A->>ME: Gerar senha provisória
        ME->>BO: POST /api/v1/acessos/{id}/senha-provisoria (fluxo 05)
    end
    A->>ME: Editar / Desativar
    ME->>BO: PUT /api/v1/acessos/{id} ou POST .../desativar
    BO->>BO: encerra as sessões da pessoa (AcessoRevogado)
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `carregando` / `vazia` / `lista` / `erro` | Tabela: nome, usuário, cargo, unidades, produtos, situação (`Pendente` = "Convite enviado", `Ativo`, `Desativado`). Filtros por situação e unidade. Botão **Novo acesso** |
| Formulário (novo) | `editando` / `enviando` / `erro-campos` | Nome, usuário, e-mail, cargo (só os que o cargo de quem edita pode dar), unidades (só as permitidas), produtos (só os contratados). E-mail obrigatório se cargo ≠ Colaborador |
| Formulário (editar) | igual | Usuário e e-mail só leitura **[Proposta]**. Aviso ao salvar: "A pessoa vai precisar entrar de novo." |
| Criado | `convite-enviado` / `oferecer-senha` | Com e-mail: "Convite enviado para c•••@exemplo.com.br." Sem e-mail: botão **Gerar senha provisória** (fluxo 05) |
| Desativar | `confirmar` | "Desativar Carlos? Ele sai de todos os produtos na hora." |

## Endpoints

Todos: `Authorization: Bearer <access token de conta-web>`, `Content-Type: application/json`. Sem CSRF (Bearer). Base `https://login.tarsys.com.br`. **[Proposta, Spec 005]** salvo onde marcado.

### `GET /api/v1/empresa`

Dados para os seletores. Resposta 200:

| Campo | Tipo | Descrição |
|---|---|---|
| `codigo` | string | Código da empresa |
| `nome` | string | Nome |
| `unidades[]` | `{ id: uuid, nome: string, ativa: boolean }` | Para o Gerente, só as dele |
| `produtos[]` | `{ produto: "CRM" \| "TARSYSBOT", vagasUsadas: int, vagasTotal: int \| null }` | Produtos contratados, com o uso de `MaxUsuarios` |

### `GET /api/v1/acessos` **[Definido o endpoint]**

Query: `situacao` (`Pendente|Ativo|Desativado`, opcional), `unidadeId` (uuid, opcional), `busca` (string, nome ou usuário, opcional), `pagina` (int ≥ 1, padrão 1), `tamanhoPagina` (1–100, padrão 50).

| Campo da resposta 200 | Tipo |
|---|---|
| `itens[].id` | uuid |
| `itens[].nome` | string |
| `itens[].usuario` | string |
| `itens[].email` | string \| null (mascarado para o Gerente? **[Spec 005]**) |
| `itens[].cargo` | `Administrador` \| `Gerente` \| `Colaborador` |
| `itens[].unidades` | uuid[] |
| `itens[].produtos` | (`CRM` \| `TARSYSBOT`)[] |
| `itens[].situacao` | `Pendente` \| `Ativo` \| `Desativado` |
| `itens[].versao` | string (concorrência: mandar de volta no `PUT`) |
| `total` | int |

### `POST /api/v1/acessos` **[Definido o endpoint]**

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `nome` | string | sim | 1 a 120 caracteres | `"Carlos Lima"` |
| `usuario` | string | sim | `^[a-z0-9._-]{3,30}$`, único na empresa | `"carlos"` |
| `email` | string \| null | sim se `cargo` ≠ `Colaborador` | E-mail válido, até 254 caracteres; não precisa ser único | `null` |
| `cargo` | string | sim | `Administrador`, `Gerente` ou `Colaborador` (o Gerente só `Colaborador`) | `"Colaborador"` |
| `unidades` | uuid[] | sim | Pelo menos 1; para o Administrador, ignorado (vale `"*"`) **[Proposta]** | `["7c6b5a49-..."]` |
| `produtos` | string[] | sim | Subconjunto dos contratados; pode ser vazio | `["CRM","TARSYSBOT"]` |

```json
{ "nome": "Carlos Lima", "usuario": "carlos", "email": null, "cargo": "Colaborador",
  "unidades": ["7c6b5a49-3827-4615-9e8d-7c6b5a493827"], "produtos": ["CRM", "TARSYSBOT"] }
```

Resposta **201** com `Location: /api/v1/acessos/{id}` e `{ "id": "3e2d1c0b-9a8f-4e7d-8c6b-5a4f3e2d1c0b", "situacao": "Pendente" }`. Com e-mail, o convite já saiu. Sem e-mail, o acesso fica `Pendente` até gerar a senha provisória **[Proposta]**.

### `PUT /api/v1/acessos/{id}` **[Definido o endpoint]**

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `cargo` | string | sim | Como no `POST` |
| `unidades` | uuid[] | sim | Como no `POST`; o Gerente só mexe nas dele |
| `produtos` | string[] | sim | Como no `POST` |
| `versao` | string | sim | A que veio na lista |

Resposta **204**. Encerra as sessões da pessoa.

### Ações **[Definido os endpoints]**

| Método e caminho | Corpo | Resposta |
|---|---|---|
| `POST /api/v1/acessos/{id}/desativar` | — | 204 (encerra as sessões) |
| `POST /api/v1/acessos/{id}/reativar` | — | 204 |
| `POST /api/v1/acessos/{id}/senha-provisoria` | — | 200 (fluxo 05) |
| `POST /api/v1/acessos/{id}/reenviar-convite` | — | 202 (só `Pendente` com e-mail) |

## Erros e o que a tela faz

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `VALIDACAO` | 400 | Campo fora da regra | Mensagem em cada campo de `errors` |
| `USUARIO_DUPLICADO` | 409 | Usuário já existe na empresa | No campo usuário: "Este usuário já existe na empresa." |
| `CARGO_NAO_PERMITIDO` | 403 | Gerente criando Gerente ou dando unidade que não tem; rebaixar ou desativar o último Administrador ativo | Toast: "Você não pode fazer isso com este cargo." |
| `LIMITE_LICENCA_ATINGIDO` | 422 | `MaxUsuarios` do produto atingido ao liberar | No campo produtos: "O limite de usuários do <produto> foi atingido. Fale com a Tarsys." |
| `NAO_ENCONTRADO` | 404 | Acesso de outra empresa ou fora das unidades do Gerente | "Acesso não encontrado." e voltar à lista |
| `CONFLITO` | 409 | `versao` desatualizada; reativar quem já está ativo | "Este acesso foi alterado por outra pessoa. Recarregue." |
| `PROIBIDO` | 403 | Token sem o escopo, Colaborador | Reiniciar o login |
| `NAO_AUTORIZADO` | 401 | Token vencido ou revogado | Fluxo 07 |

```json
{
  "type": "https://tarsys.com.br/erros/LIMITE_LICENCA_ATINGIDO",
  "title": "Limite da licença atingido",
  "status": 422,
  "detail": "O limite de 10 usuários do CRM foi atingido.",
  "instance": "/api/v1/acessos",
  "code": "LIMITE_LICENCA_ATINGIDO",
  "correlationId": "req-77e0"
}
```

## Sessão e tempos

- Administrador e Gerente usam a sessão privilegiada: 2FA (fluxo 03), ocioso de 30 min e máximo de 12 h (fluxo 07).
- Qualquer alteração ou desativação encerra as sessões **daquela pessoa** em todos os produtos.

## Situação

**[Proposta]**, fechado na **[Spec 005]**. A tela ser a área "Minha empresa" é decisão do Lucas (26/11). `GET /empresa`, paginação, `versao` e campos de lista: **[Spec 005]**.
