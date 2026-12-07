# 17 — Staff: parâmetros dos produtos

Fontes: [spec 007, US5](../../specs/007-planos-modulos-parametros/spec.md), [contrato OpenAPI](../../specs/007-planos-modulos-parametros/contracts/planos-parametros-api.openapi.yaml), [research R7 e R10](../../specs/007-planos-modulos-parametros/research.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Planos: [16](16-staff-planos-e-modulos.md).

## Quando acontece

**Parâmetros** são configurações que os produtos leem (ex.: `bot.envios.bloqueioPercentual`, quanto o Bot tolera antes de bloquear um envio). O staff cadastra a **definição** (chave, tipo, faixa, padrão) e grava **valores** em dois níveis por cima do padrão:

```
Empresa  →  Plano da licença  →  Sistema (o valor padrão da definição)
```

Vale o primeiro que existir. O produto recebe só o valor resolvido, na configuração (`parametros[]`). O nível Unidade fica no CRM.

Regras que a tela precisa conhecer:

- **Chave**: começa com `crm.` ou `bot.` conforme o produto do módulo, depois partes de letras e dígitos separadas por ponto (`bot.envios.bloqueioPercentual`). Até 150. Única.
- **Chave, tipo e módulo não mudam** depois de criados. Mostre só leitura na edição.
- **Tipos**: `bool`, `int`, `decimal`, `string`, `enum` (com `valoresPermitidos`) e `json`. O valor vai no JSON **no tipo** (número como número, não texto): `120`, `true`, `"texto"`, `{ ... }`.
- **Faixa** (`minimo`/`maximo`) vale para `int` e `decimal`. Valor fora → `422 PARAMETRO_FORA_DA_FAIXA`.
- **Escopos permitidos**: onde pode haver valor. `Sistema` é obrigatório (é o padrão). `Plano` e `Empresa` liberam os níveis; `Unidade` só informa o produto (o valor de unidade fica no CRM).
- **Editar a faixa, o enum ou os escopos** é recusado (`409 CONFLITO`) se algum valor já gravado ficaria de fora; o `detail` lista onde (`Plano BOT_INICIAL`, `Empresa EXEMPLO`). Ajuste ou remova esses valores antes.
- **Parâmetros `auth.*`** são do Backoffice (sessão, bloqueio, senha): aparecem com `produto=BACKOFFICE`, não são editados aqui (422) e aceitam valor **só na empresa**.
- **Quem é avisado**: criar a definição ou mudar os escopos avisa todas as empresas do produto; mudar o padrão avisa só quem usa o padrão; valor no plano avisa as empresas do plano sem valor próprio; valor na empresa avisa a empresa. Descrição e faixa não avisam. `auth.*` não avisa produto.

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Parâmetros do TarsysBot
    F->>BO: GET /api/v1/parametros?produto=TARSYSBOT
    BO-->>F: 200 [definições]
    S->>F: Nova definição
    F->>BO: POST /api/v1/parametros
    alt criada
        BO-->>F: 201 + Location /api/v1/parametros/{chave}
    else chave repetida
        BO-->>F: 409 CONFLITO
    else campos
        BO-->>F: 400 VALIDACAO / 422 PARAMETRO_FORA_DA_FAIXA (padrão)
    end
    S->>F: Editar definição
    F->>BO: PUT /api/v1/parametros/{chave}
    BO-->>F: 204 ou 409 CONFLITO (valor gravado ficaria fora)
    S->>F: Valor no plano BOT_INICIAL
    F->>BO: PUT /api/v1/parametros/{chave}/valores/planos/{planoId} { valor: 120 }
    BO-->>F: 204 / 422
    S->>F: Valor na empresa
    F->>BO: PUT /api/v1/parametros/{chave}/valores/empresas/{empresaId} { valor: 150 }
    BO-->>F: 204 / 422
    S->>F: Parâmetros da empresa
    F->>BO: GET /api/v1/empresas/{id}/parametros?produto=TARSYSBOT
    BO-->>F: 200 [valor resolvido e origem]
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Definições | `lista` / `vazia` | Filtro por produto (`CRM`, `TARSYSBOT`, `BACKOFFICE`) e módulo; agrupar por módulo (proposta). Linha: chave, tipo, padrão, faixa, escopos. `auth.*` sem botão **Editar** |
| Nova definição | `editando` / `enviando` / `erro-campos` | Módulo (do produto, [16](16-staff-planos-e-modulos.md)), chave (sugira o prefixo `crm.`/`bot.`), tipo, padrão (campo conforme o tipo), mínimo e máximo (só `int`/`decimal`), valores do enum (só `enum`), escopos em checkboxes com `Sistema` travado, descrição |
| Editar definição | `editando` / `conflito-valores` | Chave, tipo e módulo só leitura. Em 409: mostre o `detail` ("Valores gravados ficariam fora da definição nova: Plano BOT_INICIAL. Ajuste ou remova esses valores antes.") |
| Detalhe | `carregado` | A definição e a tabela de valores gravados (escopo, plano ou empresa pelo código, valor), cada um com **Alterar** e **Remover** |
| Valor no plano / na empresa | `editando` / `enviando` / `erro` | Campo no tipo da definição, com a faixa como dica. Remover pede confirmação: "Remover o valor do plano? As empresas dele sem valor próprio voltam ao padrão (100)." |
| Parâmetros da empresa | `lista` | Dentro da empresa: seletor de produto; linha com chave, valor resolvido e selo da origem (`Empresa`, `Plano`, `Sistema`); **Definir na empresa** / **Remover da empresa** quando `Empresa` está nos escopos |

## Endpoints

### `GET /api/v1/parametros?produto=&modulo=`

Filtros opcionais: `produto` (`CRM`, `TARSYSBOT`, `BACKOFFICE`), `modulo` (código exato). Ordem: chave.

```json
[
  {
    "chave": "bot.envios.bloqueioPercentual", "tipo": "int", "modulo": "BOT.CAMPANHAS", "valorPadrao": 100,
    "escoposPermitidos": ["Sistema", "Plano", "Empresa"], "descricao": "Percentual de bloqueio dos envios.",
    "minimo": 50, "maximo": 200, "valoresPermitidos": null, "somenteStaff": true
  }
]
```

### `POST /api/v1/parametros`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `chave` | string | sim | `^(crm\|bot)(\.[A-Za-z0-9]+)+$`, prefixo do produto do módulo, até 150, única | `"bot.envios.bloqueioPercentual"` |
| `tipo` | string | sim | `bool`, `int`, `decimal`, `string`, `enum`, `json` | `"int"` |
| `modulo` | string | sim | módulo existente de `CRM` ou `TARSYSBOT` | `"BOT.CAMPANHAS"` |
| `valorPadrao` | JSON | sim | no tipo; dentro da faixa e do enum | `100` |
| `escoposPermitidos` | string[] | sim | com `Sistema`, sem repetir; `Sistema`, `Plano`, `Empresa`, `Unidade` | `["Sistema", "Plano", "Empresa"]` |
| `descricao` | string | sim | 1 a 500 | `"Percentual de bloqueio dos envios."` |
| `minimo` / `maximo` | número \| null | não | `minimo ≤ maximo` | `50` / `200` |
| `valoresPermitidos` | string[] \| null | só `enum` | lista dos valores aceitos | `["baixo", "alto"]` |

Resposta **201** com `Location: /api/v1/parametros/{chave}` e `{ "chave": "..." }`.

### `GET /api/v1/parametros/{chave}`

A definição (como na lista) mais `valores`:

```json
{
  "chave": "bot.envios.bloqueioPercentual", "tipo": "int", "modulo": "BOT.CAMPANHAS", "valorPadrao": 100,
  "escoposPermitidos": ["Sistema", "Plano", "Empresa"], "descricao": "Percentual de bloqueio dos envios.",
  "minimo": 50, "maximo": 200, "valoresPermitidos": null, "somenteStaff": true,
  "valores": [
    { "escopo": "Plano", "escopoId": "0193c0a1-...", "nome": "BOT_INICIAL", "valor": 120 },
    { "escopo": "Empresa", "escopoId": "0193b7e2-...", "nome": "EXEMPLO", "valor": 150 }
  ]
}
```

### `PUT /api/v1/parametros/{chave}`

Mesmo corpo do POST **sem** `chave`. `tipo` e `modulo` vão iguais aos atuais (diferente → 400). Resposta **204**.

### `PUT|DELETE /api/v1/parametros/{chave}/valores/planos/{planoId}`

`PUT` com `{ "valor": 120 }` (no tipo da definição). Precisa de `Plano` nos escopos e de um plano do mesmo produto do módulo. `DELETE` é idempotente (204 também sem valor). Respostas **204**.

### `PUT|DELETE /api/v1/parametros/{chave}/valores/empresas/{empresaId}`

Igual, no nível Empresa. Vale também para `auth.*` (ex.: `auth.bloqueio.tentativas`).

### `GET /api/v1/empresas/{id}/parametros?produto=`

`produto` obrigatório: `CRM`, `TARSYSBOT` ou `BACKOFFICE` (`auth.*`). O plano usado é o da licença que a configuração usa (a não cancelada; sem ela, a cancelada mais recente).

```json
[
  { "chave": "bot.envios.bloqueioPercentual", "tipo": "int", "modulo": "BOT.CAMPANHAS", "valor": 120, "origem": "Plano",
    "escoposPermitidos": ["Sistema", "Plano", "Empresa"] }
]
```

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Chave fora do padrão ou do prefixo; tipo desconhecido; módulo de produto inexistente; escopos sem `Sistema` ou repetidos; `minimo > maximo`; valor (ou padrão) de outro tipo (`errors.valor`); `tipo` ou `modulo` diferente do atual na edição; `produto` fora da lista | Mensagem no campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Definição, plano ou empresa não existe | "Não encontrado." |
| 409 | `CONFLITO` | Chave repetida; edição deixaria valor gravado fora (detail lista os escopos); duas gravações juntas do mesmo valor | Mostre o `detail` |
| 422 | `PARAMETRO_FORA_DA_FAIXA` | Valor ou padrão fora da faixa ou do enum | Mensagem no campo do valor, com o `detail` ("... aceita valores de 50 a 200.") |
| 422 | `REGRA_NEGOCIO` | Definição de módulo fora de CRM/Bot (ex.: `BACKOFFICE.AUTH`); editar `auth.*`; valor num escopo não permitido (ex.: `auth.*` no plano); plano de outro produto | Mostre o `detail`; esconda as ações que a definição não permite |

```json
{
  "type": "https://tarsys.com.br/erros/PARAMETRO_FORA_DA_FAIXA",
  "title": "Parâmetro fora da faixa",
  "status": 422,
  "detail": "bot.envios.bloqueioPercentual aceita valores de 50 a 200.",
  "instance": "/api/v1/parametros/bot.envios.bloqueioPercentual/valores/planos/0193c0a1-0000-7000-8000-000000000000",
  "code": "PARAMETRO_FORA_DA_FAIXA",
  "correlationId": "01a24f0c2b7e4c1d9e8f7a6b5c4d3e2f"
}
```

## Situação

- **[Definido na 007]** Definições, valores no plano e na empresa, leitura resolvida com a origem e a configuração com o nível Plano (US5): implementados e testados.
- **[Para o CRM e o Bot]** Combinar com o staff as chaves, tipos e padrões de cada produto; o produto lê os valores em `parametros[]` da configuração.
- **[Em aberto]** Ordem e agrupamento na tela (por módulo é a proposta).
