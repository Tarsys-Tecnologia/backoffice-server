# 13 — Staff: acessos das empresas

Fontes: [spec 003, US4](../../specs/003-login-unico/spec.md) (FR-029 a FR-031a), [contrato OpenAPI](../../specs/003-login-unico/contracts/staff-acessos-api.openapi.yaml), [data-model](../../specs/003-login-unico/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 acesso do staff, §5 erros). Relacionados: [04 — Convite](04-primeiro-acesso-por-convite.md), [05 — Senha provisória](05-senha-provisoria-e-troca-obrigatoria.md), [10 — Empresas](10-staff-empresas.md).

## Quando acontece

O staff da Tarsys, no painel interno, cuida das pessoas que entram nos produtos de uma empresa cliente: **define o administrador** da empresa, cria gerentes e colaboradores, muda cargo, unidades e produtos, desativa, reativa, gera senha provisória e reenvia convite. **[Lucas, 02/12]** Na 005 o próprio Administrador e o Gerente ganham a área "Minha empresa" (fluxo 09), com as mesmas regras e as restrições de gerente.

"Definir administrador" **é** criar um acesso com `cargo: "Administrador"`: ele nasce `Pendente`, vale para todas as unidades, recebe os produtos com licença não cancelada (se a lista vier vazia) e o convite sai por e-mail.

## Autenticação

- **Login do staff (padrão):** o painel entra pelo fluxo 01 com `client_id=backoffice-web` (o staff passa pelo código do e-mail, fluxo 03) e manda `Authorization: Bearer <access token>`. O token precisa ser do `backoffice-web`, com `aud = BACKOFFICE` e `cargo = StaffTarsys`; token de outro cliente ou de outro cargo → **403** `PROIBIDO`.
- **Chave provisória:** `X-Chave-Staff` continua aceita **fora de produção, até o painel do staff ter login** (adiado na 005, Q1), para o painel não quebrar enquanto o login do front fica pronto ([00 §2.1](00-referencia-comum.md)). Em produção, só o token.
- Sem nenhum dos dois → **401** `NAO_AUTORIZADO`.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff
    participant P as Painel (backoffice-web)
    participant BO as Backoffice
    actor N as Pessoa nova
    S->>P: Nova pessoa (na empresa)
    P->>BO: POST /api/v1/empresas/{empresaId}/acessos (Bearer)
    BO-->>P: 201 { id, situacao: "Pendente" }
    alt com e-mail
        BO->>N: convite (fluxo 04)
    else sem e-mail (Colaborador)
        S->>P: Gerar senha provisória
        P->>BO: POST .../acessos/{id}/senha-provisoria
        BO-->>P: 200 { senhaProvisoria, validaAte } (mostrar uma vez)
        S->>N: entrega a senha (fluxo 05)
    end
    S->>P: Editar / Desativar / Reativar / Reenviar convite
    P->>BO: PUT .../acessos/{id} ou POST .../acessos/{id}/{acao}
    BO->>BO: alteração de cargo, unidades, produtos ou desativação derruba as sessões da pessoa
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista (dentro da empresa) | `carregando` / `vazia` / `lista` / `erro` | Nome, usuário, e-mail, cargo, situação (`Pendente` = "Convite enviado" ou "Aguardando senha", `Ativo`, `Desativado`), produtos. Filtro de situação e busca por nome ou usuário. Botões **Definir administrador** (quando a empresa não tem Administrador ativo) e **Nova pessoa** |
| Formulário (novo) | `editando` / `enviando` / `erro-campos` | Nome, usuário, e-mail, cargo, unidades (só para Gerente e Colaborador), produtos (só os licenciados), "pedir código por e-mail" (só Colaborador com e-mail). E-mail obrigatório se o cargo não for Colaborador |
| Formulário (editar) | `editando` / `enviando` / `conflito-versao` | Usuário só leitura. Aviso ao salvar mudança de cargo, unidades ou produtos: "A pessoa vai precisar entrar de novo." Em 409 de versão: "Alterado por outra pessoa. Recarregue." |
| Senha provisória | `mostrando` | A senha em destaque, com **Copiar** e a validade. Aviso: "Ela aparece só agora." Sair da tela apaga a senha da memória |
| Desativar | `confirmar` | "Desativar {nome}? Ele sai de todos os produtos na hora." |

## Endpoints

Base: `/api/v1/empresas/{empresaId}/acessos`. Todos com `Authorization: Bearer` (ou `X-Chave-Staff` fora de produção).

### `GET /api/v1/empresas/{empresaId}/acessos`

Query: `situacao` (`Pendente`, `Ativo`, `Desativado`, opcional), `busca` (parte do nome ou do usuário, opcional). Ordenada por nome.

| Campo (cada item) | Tipo |
|---|---|
| `id` | uuid |
| `nome` | string |
| `usuario` | string |
| `email` | string \| null |
| `cargo` | `StaffTarsys` \| `Administrador` \| `Gerente` \| `Colaborador` |
| `situacao` | `Pendente` \| `Ativo` \| `Desativado` |
| `produtos` | (`CRM` \| `TARSYSBOT` \| `BACKOFFICE`)[] |

### `GET /api/v1/empresas/{empresaId}/acessos/{id}`

Os campos da lista mais: `unidades` (uuid[]; vazio = todas, para Administrador e Staff), `doisFatores` (boolean), `bloqueado` (boolean: errou a senha várias vezes e está no tempo de bloqueio), `senhaProvisoriaAte` (date-time \| null), `versao` (string, para o `PUT`). Acesso de outra empresa → 404.

### `POST /api/v1/empresas/{empresaId}/acessos`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `nome` | string | sim | 1 a 120 | `"Carlos Lima"` |
| `usuario` | string | sim | `^[a-z0-9._-]{3,30}$` (maiúsculas viram minúsculas); único na empresa | `"carlos"` |
| `email` | string \| null | sim para Administrador, Gerente e Staff | e-mail válido, até 254; **não precisa ser único** (duas pessoas da família podem usar o mesmo) | `"carlos@exemplo.com.br"` |
| `cargo` | string | sim | `Administrador`, `Gerente`, `Colaborador` (`StaffTarsys` só na empresa TARSYS, e a TARSYS só tem staff) | `"Colaborador"` |
| `unidades` | uuid[] | sim | Gerente e Colaborador: ao menos 1 unidade **ativa da empresa**. Administrador e Staff: ignorado (todas) | `["7c6b5a49-..."]` |
| `produtos` | string[] | sim | Só produtos com licença não cancelada da empresa. Administrador com lista vazia recebe todos os licenciados | `["CRM"]` |
| `doisFatores` | boolean | não | Só para Colaborador com e-mail (os outros cargos sempre passam pelo código) | `false` |

Resposta **201** com `Location: /api/v1/empresas/{empresaId}/acessos/{id}` e `{ "id": "…", "situacao": "Pendente" }`. Com e-mail, o convite já foi para a fila.

### `PUT /api/v1/empresas/{empresaId}/acessos/{id}`

Corpo: `nome`, `email`, `cargo`, `unidades`, `produtos`, `doisFatores` (mesmas regras do `POST`) e `versao` (a do detalhe). O usuário não muda. Resposta **204**. Mudança de cargo, unidades ou produtos derruba as sessões da pessoa.

### `POST /api/v1/empresas/{empresaId}/acessos/{id}/desativar` · `/reativar` · `/reenviar-convite`

Sem corpo. Resposta **204**. Desativar derruba as sessões na hora. Reativar volta a `Ativo` (ou a `Pendente`, se a pessoa ainda não tinha senha). Reenviar convite só para `Pendente` com e-mail; o link anterior deixa de valer.

### `POST /api/v1/empresas/{empresaId}/acessos/{id}/senha-provisoria`

Sem corpo. Resposta **200** com `Cache-Control: no-store`:

```json
{ "senhaProvisoria": "k7mq3vxa9ret", "validaAte": "2026-12-05T15:00:00Z" }
```

12 letras minúsculas e dígitos, sem `l`, `o`, `0` e `1`; vale `auth.senhaProvisoria.validadeHoras` (72 h). Troca obrigatória no primeiro login (fluxo 05). Gerar uma nova derruba as sessões da pessoa e invalida a anterior.

## Erros

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Campo fora das regras (`errors.usuario`, `errors.email`, `errors.unidades`...) | Mensagem no campo |
| 401 | `NAO_AUTORIZADO` | Sem token/chave, token inválido ou vencido | Voltar ao login do painel |
| 403 | `PROIBIDO` | Token que não é do staff | "Sem permissão." |
| 403 | `CARGO_NAO_PERMITIDO` | Desativar ou rebaixar o **último Administrador ativo** da empresa | "A empresa precisa de ao menos um Administrador ativo." |
| 404 | `NAO_ENCONTRADO` | Empresa ou acesso inexistente, ou acesso de outra empresa | "Não encontrado." |
| 409 | `USUARIO_DUPLICADO` | Usuário já existe na empresa | Erro no campo **Usuário** |
| 409 | `CONFLITO` | `versao` desatualizada; ação inválida para a situação (reativar um ativo, reenviar convite de quem já ativou, senha provisória para desativado) | Usar o `detail`; em versão, **Recarregar** |
| 422 | `REGRA_NEGOCIO` | Unidade inativa ou de outra empresa; produto sem licença; staff fora da TARSYS; reenviar convite sem e-mail | Usar o `detail` |
| 422 | `LIMITE_LICENCA_ATINGIDO` | Sem vaga (`MaxUsuarios`) no produto ao criar, acrescentar o produto ou reativar; `errors.produtos` lista os produtos. O staff também respeita o limite **[Definido na 007]** | Marcar os produtos e mostrar o `detail`; para liberar, suba o limite na licença ([12](12-staff-licencas.md)) ou desative um acesso |

## Situação

- **[Definido]** Implementado e testado na spec 003 (fase 6).
- **[Definido na 007]** Limite de usuários por produto (`MaxUsuarios`) nas três liberações, também pelo staff e com pedidos simultâneos. Acesso de staff (`BACKOFFICE`) não tem limite.
- **[Definido na 005]** A versão do cliente (Administrador e Gerente) é o [fluxo 09](09-minha-empresa-gestao-de-acessos.md), com as restrições do Gerente e os mesmos casos de uso.
- **[Definido]** Implementado na spec 004 (US3): desativar, alterar (cargo, unidades ou produtos) ou gerar senha provisória manda `AcessoRevogado` a cada produto (CRM, Bot) que a pessoa tinha antes; em segundos a API do produto recusa os tokens anteriores e a pessoa precisa entrar de novo. Editar só o nome não derruba nada. Acesso de staff não gera evento (não entra nos produtos).
