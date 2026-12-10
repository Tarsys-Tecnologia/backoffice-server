# 09 — Minha empresa: gestão de acessos

Fontes: [visão §7.2, §7.8, §8.4](../produto/visao-e-arquitetura.md), [spec 005](../../specs/005-gestao-de-acessos-minha-empresa/spec.md), contrato [`minha-empresa-api.openapi.yaml`](../../specs/005-gestao-de-acessos-minha-empresa/contracts/minha-empresa-api.openapi.yaml). Comum: [00 — Referência](00-referencia-comum.md) (§5 erros, §7 OIDC, §8 claims).

## Quando acontece

Um **Administrador** ou **Gerente** abre a área "Minha empresa", em `https://login.tarsys.com.br/minha-empresa` **[Proposta: rota do front]**, no mesmo front do login e igual para todos os produtos **[Lucas, 26/11]**. Os fronts do CRM e do Bot só põem um link para ela. A área é o cliente OIDC `conta-web`, escopo `backoffice.acessos` (fluxo 01). Colaborador recebe `access_denied` no authorize.

## O que cada cargo pode fazer **[Definido na 005]**

| Ação | Administrador | Gerente |
|---|---|---|
| Ver acessos | Todos da empresa, inclusive o próprio | Só **Colaborador** com **pelo menos uma** unidade dele; o resto, para ele, não existe (404) |
| Criar acesso | Administrador, Gerente ou Colaborador | Só **Colaborador**, só com unidades dele |
| Mudar cargo | Sim (não pode rebaixar o último Administrador ativo) | Não |
| Mudar unidades | Substitui a lista | Mexe só nas dele: as outras unidades do colaborador ficam como estão |
| Liberar produtos (CRM, Bot) | Sim, entre os contratados | Sim, entre os contratados **[Lucas, 06/12, Q3]** |
| Ver o e-mail | Completo | Completo **[Lucas, 06/12, Q2]** |
| Desativar / reativar | Sim (não pode desativar o último Administrador ativo) | Os colaboradores que vê |
| Senha provisória / reenviar convite | Sim | Os colaboradores que vê |
| Nome, e-mail, "pedir código por e-mail" | Não (só o staff, fluxo 13) | Não |
| Qualquer ação no **próprio** acesso | Não: 403 **[Lucas, 06/12, Q4]** | Não: 403 |

A tela usa as claims `cargo` e `unidades` do token ([00 §8](00-referencia-comum.md#8-como-o-front-lê-o-token)) para mostrar ou esconder botões. A API confere tudo de novo e relê o cargo e as unidades do banco a cada pedido: um Gerente rebaixado ou que perdeu uma unidade perde o poder no pedido seguinte, sem esperar o token vencer.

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
    ME->>BO: GET /api/v1/acessos?pagina=1
    A->>ME: Novo acesso
    ME->>BO: POST /api/v1/acessos
    alt com e-mail
        BO->>N: convite (fluxo 04)
    else sem e-mail
        A->>ME: Gerar senha provisória
        ME->>BO: POST /api/v1/acessos/{id}/senha-provisoria (fluxo 05)
    end
    A->>ME: Editar / Desativar
    ME->>BO: GET /api/v1/acessos/{id} (versao)
    ME->>BO: PUT /api/v1/acessos/{id} ou POST .../desativar
    BO->>BO: encerra as sessões da pessoa e avisa os produtos (AcessoRevogado)
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `carregando` / `vazia` / `lista` / `erro` | Tabela: nome, usuário, e-mail, cargo, unidades, produtos, situação (`Pendente` = "Convite enviado", `Ativo`, `Desativado`). Filtros por situação, unidade e busca; paginação. Botão **Novo acesso**. Sem botões de ação na linha do próprio acesso |
| Formulário (novo) | `editando` / `enviando` / `erro-campos` | Nome, usuário, e-mail, cargo (só os que quem edita pode dar), unidades (só as de `GET /empresa`), produtos (só os de `GET /empresa`). E-mail obrigatório se cargo ≠ Colaborador |
| Formulário (editar) | igual | Nome, usuário e e-mail só leitura. Cargo só para o Administrador. Aviso ao salvar: "A pessoa vai precisar entrar de novo." |
| Criado | `convite-enviado` / `oferecer-senha` | Com e-mail: "Convite enviado para carlos@exemplo.com.br." Sem e-mail: botão **Gerar senha provisória** (fluxo 05) |
| Desativar | `confirmar` | "Desativar Carlos? Ele sai de todos os produtos na hora." |

## Endpoints **[Definido na 005]**

Todos: `Authorization: Bearer <access token do conta-web>`, `Content-Type: application/json`. Sem CSRF (Bearer). O `X-Chave-Staff` não vale aqui. Base `https://login.tarsys.com.br`. A empresa vem sempre do token (`tenant_id`): nenhuma rota recebe a empresa.

### `GET /api/v1/empresa`

Dados para os seletores. Resposta 200:

| Campo | Tipo | Descrição |
|---|---|---|
| `codigo` | string | Código da empresa |
| `nome` | string | Nome |
| `unidades[]` | `{ id: uuid, nome: string, ativa: boolean }` | Administrador: todas, na ordem de criação. Gerente: só as dele (ativas) |
| `produtos[]` | `{ produto: "CRM" \| "TARSYSBOT", vagasUsadas: int, vagasTotal: int \| null, cobranca: { faturaVencida: boolean, suspensaoPrevistaEm: date \| null } }` | Produtos com licença não cancelada. `vagasUsadas` = acessos `Pendente` ou `Ativo` com o produto. `vagasTotal` = `MaxUsuarios` da licença (plano ou sobrescrita); `null` = sem limite **[Definido na 007]**. Com `vagasUsadas >= vagasTotal`, desabilite o produto ao criar, editar ou reativar ("Sem vaga no TarsysBot: 2 de 2.") |

```json
{ "codigo": "PADARIA", "nome": "Padaria Pão Quente",
  "unidades": [ { "id": "7c6b5a49-3827-4615-9e8d-7c6b5a493827", "nome": "Loja 1", "ativa": true } ],
  "produtos": [ { "produto": "CRM", "vagasUsadas": 6, "vagasTotal": null, "cobranca": { "faturaVencida": false, "suspensaoPrevistaEm": null } },
                { "produto": "TARSYSBOT", "vagasUsadas": 2, "vagasTotal": 2, "cobranca": { "faturaVencida": true, "suspensaoPrevistaEm": "2026-12-21" } } ] }
```

**Aviso de cobrança** **[Definido na 008]**: com `cobranca.faturaVencida`, mostre uma faixa vermelha no topo da Minha empresa, para o Administrador e para o Gerente: "Há fatura vencida do {produto}. A licença será suspensa em {suspensaoPrevistaEm}." Para o Administrador, com o link **Ver faturas** ([20](20-minha-empresa-faturas.md)); o Gerente não vê valores nem a tela de faturas. A data vem da fatura vencida mais antiga do produto; depois da suspensão ela fica no passado e a faixa continua até o pagamento.

### `GET /api/v1/acessos`

Query: `situacao` (`Pendente|Ativo|Desativado`, opcional), `unidadeId` (uuid, opcional), `busca` (até 120 caracteres, nome ou usuário, sem diferença de maiúsculas, opcional), `pagina` (int ≥ 1, padrão 1), `tamanhoPagina` (1–100, padrão 50). Fora disso: 400 `VALIDACAO`.

Ordem: nome, depois id (estável entre páginas). O Gerente só recebe os colaboradores que vê, mesmo filtrando por uma unidade que não é dele.

| Campo da resposta 200 | Tipo |
|---|---|
| `itens[].id` | uuid |
| `itens[].nome` | string |
| `itens[].usuario` | string |
| `itens[].email` | string \| null (completo, também para o Gerente) |
| `itens[].cargo` | `Administrador` \| `Gerente` \| `Colaborador` |
| `itens[].unidades` | uuid[] (vazio = todas, Administrador) |
| `itens[].produtos` | (`CRM` \| `TARSYSBOT`)[] |
| `itens[].situacao` | `Pendente` \| `Ativo` \| `Desativado` |
| `itens[].versao` | string (mandar de volta no `PUT`) |
| `total` | int (com os mesmos filtros) |
| `pagina`, `tamanhoPagina` | int (os pedidos) |

### `GET /api/v1/acessos/{id}`

Resposta 200: os campos do item mais `doisFatores` (boolean), `bloqueado` (boolean) e `senhaProvisoriaAte` (data-hora \| null). Fora do alcance: 404.

### `POST /api/v1/acessos`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `nome` | string | sim | 1 a 120 caracteres | `"Carlos Lima"` |
| `usuario` | string | sim | `^[a-z0-9._-]{3,30}$`, único na empresa | `"carlos"` |
| `email` | string \| null | sim se `cargo` ≠ `Colaborador` | E-mail válido, até 254 caracteres; não precisa ser único | `null` |
| `cargo` | string | sim | `Administrador`, `Gerente` ou `Colaborador` (o Gerente só `Colaborador`) | `"Colaborador"` |
| `unidades` | uuid[] | sim | Pelo menos 1 unidade ativa da empresa (o Gerente, só as dele); ignorado para Administrador | `["7c6b5a49-..."]` |
| `produtos` | string[] | sim | Entre os contratados; pode ser vazio (Administrador com lista vazia recebe todos os contratados) | `["CRM"]` |

```json
{ "nome": "Carlos Lima", "usuario": "carlos", "email": null, "cargo": "Colaborador",
  "unidades": ["7c6b5a49-3827-4615-9e8d-7c6b5a493827"], "produtos": ["CRM"] }
```

Resposta **201** com `Location: /api/v1/acessos/{id}` e `{ "id": "3e2d1c0b-9a8f-4e7d-8c6b-5a4f3e2d1c0b", "situacao": "Pendente" }`. Com e-mail, o convite já está na fila. Sem e-mail, o acesso fica `Pendente` até a pessoa entrar com a senha provisória.

### `PUT /api/v1/acessos/{id}`

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `cargo` | string | sim | Como no `POST`. O Gerente manda o cargo atual (mudar → 403) |
| `unidades` | uuid[] | sim | Administrador: a lista nova. Gerente: só as unidades **dele** que devem ficar; as outras do colaborador continuam. Se não sobrar nenhuma: 400 |
| `produtos` | string[] | sim | Como no `POST` |
| `versao` | string | sim | A do detalhe ou da lista; diferente da atual → 409 |

Resposta **204**. Encerra as sessões da pessoa. Nome, e-mail e "pedir código por e-mail" ficam como estão (só o staff muda). Por isso, promover a Gerente ou Administrador alguém **sem e-mail** dá 400: peça à Tarsys para pôr o e-mail antes.

### Ações

| Método e caminho | Corpo | Resposta |
|---|---|---|
| `POST /api/v1/acessos/{id}/desativar` | — | 204 (encerra as sessões e avisa os produtos); já desativado → 409 |
| `POST /api/v1/acessos/{id}/reativar` | — | 204 (volta a `Ativo`, ou a `Pendente` se a pessoa ainda não tem senha); não desativado → 409 |
| `POST /api/v1/acessos/{id}/senha-provisoria` | — | 200 `{ senhaProvisoria, validaAte }`, `Cache-Control: no-store` (fluxo 05); desativado → 409 |
| `POST /api/v1/acessos/{id}/reenviar-convite` | — | 204; o link anterior deixa de valer (fluxo 04). Sem e-mail → 422; não `Pendente` → 409 |

## Erros e o que a tela faz

Ordem em que a API confere: token (401/403 `PROIBIDO`) → próprio acesso (403) → fora do alcance (404) → cargo e unidades (403) → regras do acesso.

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `VALIDACAO` | 400 | Campo fora da regra; cargo privilegiado sem e-mail; nenhuma unidade sobrando; filtro ou página inválidos | Mensagem em cada campo de `errors` |
| `USUARIO_DUPLICADO` | 409 | Usuário já existe na empresa | No campo usuário: "Este usuário já existe na empresa." |
| `CARGO_NAO_PERMITIDO` | 403 | Gerente criando Gerente ou Administrador, dando unidade que não tem ou mudando cargo; rebaixar ou desativar o último Administrador ativo; qualquer ação no próprio acesso | Toast: "Você não pode fazer isso." |
| `REGRA_NEGOCIO` | 422 | Unidade inativa ou de outra empresa; produto sem licença; reenviar convite sem e-mail; empresa desativada | Toast com o `detail` |
| `LIMITE_LICENCA_ATINGIDO` | 422 | Sem vaga no produto ao **criar** um acesso com ele, **acrescentá-lo** num acesso (editar um que já tinha não conta) ou **reativar** um acesso desativado. `errors.produtos` lista os produtos sem vaga; nada é gravado. Baixar o limite não tira o produto de ninguém **[Definido na 007]** | Marque os produtos de `errors.produtos` e mostre o `detail`; recarregue `GET /api/v1/empresa` para atualizar as vagas |
| `NAO_ENCONTRADO` | 404 | Acesso de outra empresa ou fora do alcance do Gerente | "Acesso não encontrado." e voltar à lista |
| `CONFLITO` | 409 | `versao` desatualizada; desativar quem já está desativado; reativar quem não está; senha provisória de desativado; reenviar convite de quem não está `Pendente` | "Este acesso foi alterado por outra pessoa. Recarregue." |
| `PROIBIDO` | 403 | Token de outro cliente ou sem o escopo; quem pede deixou de ser Administrador ou Gerente ativo | Reiniciar o login (fluxo 01) |
| `NAO_AUTORIZADO` | 401 | Sem token, token vencido ou inválido (o `X-Chave-Staff` não vale aqui) | Fluxo 07 |

```json
{
  "type": "https://tarsys.com.br/erros/CARGO_NAO_PERMITIDO",
  "title": "Cargo não permitido",
  "status": 403,
  "detail": "O Gerente cria só acessos de Colaborador.",
  "instance": "/api/v1/acessos",
  "code": "CARGO_NAO_PERMITIDO",
  "correlationId": "req-77e0"
}
```

## Sessão e tempos

- Administrador e Gerente usam a sessão privilegiada: código do e-mail (fluxo 03), ocioso de 30 min e máximo de 12 h (fluxo 07).
- Qualquer alteração ou desativação encerra as sessões **daquela pessoa** em todos os produtos.
- Toda operação entra na auditoria com quem fez.

## Situação

**Definido e implementado na 005.** A tela ser a área "Minha empresa" é decisão do Lucas (26/11); e-mail completo para o Gerente, produtos pelo Gerente e nada no próprio acesso, decisões do Lucas (06/12). Limite de usuários por produto (`vagasTotal`, `LIMITE_LICENCA_ATINGIDO` ao criar, acrescentar produto e reativar): **[Definido na 007]**; a sessão de suporte do staff (006) não ocupa vaga. A rota do front (`/minha-empresa`) é proposta.
