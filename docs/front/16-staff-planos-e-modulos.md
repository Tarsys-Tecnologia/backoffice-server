# 16 — Staff: planos e módulos

Fontes: [spec 007, US1, US2 e US4](../../specs/007-planos-modulos-parametros/spec.md), [contrato OpenAPI](../../specs/007-planos-modulos-parametros/contracts/planos-parametros-api.openapi.yaml), [data-model](../../specs/007-planos-modulos-parametros/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Licenças: [12](12-staff-licencas.md). Parâmetros do plano: [17](17-staff-parametros.md).

## Quando acontece

A Tarsys vende cada produto (CRM e TarsysBot) em **planos**. O plano diz quais **módulos** a empresa usa e os **limites** dela (usuários, unidades, instâncias, mensagens). A licença de cada empresa aponta para um plano do catálogo ([12](12-staff-licencas.md)). Duas telas:

1. **Catálogo de planos** (menu do staff): lista por produto, criar, editar, arquivar e reativar.
2. **Módulos da empresa** (dentro da empresa, [10](10-staff-empresas.md)): os módulos que a empresa usa de fato, com **exceções** por cima do plano (ex.: ligar `BOT.CAMPANHAS` para um piloto sem mudar o plano de todo mundo).

Regras que a tela precisa conhecer:

- **Código do plano** é a identidade que os produtos recebem (`licenca.plano` na configuração): letras maiúsculas, dígitos e `_`, de 2 a 50, começando por letra (`BOT_INICIAL`). Não muda depois de criado; não se repete no mesmo produto.
- **Todo plano inclui o `*.CORE`** do produto (`CRM.CORE`, `BOT.CORE`). Mostre o CORE marcado e travado.
- **Módulos são um catálogo fixo** (só leitura): `GET /api/v1/produtos/{produto}/modulos`. Novos módulos chegam por versão do sistema.
- **Limites**: catálogo fixo `MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`, inteiros ≥ 0. **Campo vazio = sem limite** (a chave não vai no JSON). `0` é um limite de verdade (nenhum).
- **Editar um plano muda na hora a configuração de todas as empresas com licença não cancelada nele**; os produtos são avisados (`ConfiguracaoTenantAlterada`). Mostre o aviso com o número de licenças (`licencas` do plano). Mudar só nome ou descrição não avisa ninguém.
- **Arquivar** tira o plano das opções de licença nova; quem já está nele continua. Reativar devolve.
- **Planos legados**: a migração da 007 criou um plano por texto de plano antigo (ex.: `PILOTO`, `TRIAL`), com todos os módulos e sem limites, para nada mudar nos produtos. O staff pode editar, arquivar ou mover as licenças para planos novos.
- **Exceção de módulo**: liga um módulo fora do plano ou desliga um do plano, **só para aquela empresa**. Uma por módulo; trocar substitui. Remover volta ao plano. O `*.CORE` não desliga. Precisa de licença não cancelada do produto.

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Máquina de estados do plano

```mermaid
stateDiagram-v2
    [*] --> Ativo: criar
    Ativo --> Arquivado: arquivar
    Arquivado --> Ativo: reativar
```

Arquivar um arquivado (ou reativar um ativo) → **409 `CONFLITO`**. Plano não é apagado.

| Situação | Botões |
|---|---|
| `Ativo` | **Editar**, **Arquivar** |
| `Arquivado` | **Editar**, **Reativar** |

## Origem do módulo na empresa

| `origem` | `ligado` | Quer dizer | Botões |
|---|---|---|---|
| `Plano` | `true` | Vem do plano | **Desligar** (exceto `*.CORE`) |
| `ForaDoPlano` | `false` | O plano não inclui | **Ligar** |
| `LigadoPorExcecao` | `true` | Ligado só para esta empresa | **Desligar**, **Voltar ao plano** |
| `DesligadoPorExcecao` | `false` | Desligado só para esta empresa | **Ligar**, **Voltar ao plano** |

**Ligar** e **Desligar** = `PUT` com `ligado`; **Voltar ao plano** = `DELETE`. Ligar um módulo que o plano já tem grava a exceção (passa a valer mesmo se o plano mudar), mas não avisa o produto porque nada mudou para ele.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Abre o catálogo (produto TARSYSBOT)
    F->>BO: GET /api/v1/planos?produto=TARSYSBOT
    BO-->>F: 200 [planos]
    S->>F: Novo plano
    F->>BO: GET /api/v1/produtos/TARSYSBOT/modulos
    BO-->>F: 200 [módulos em ordem]
    F->>BO: POST /api/v1/planos
    alt criado
        BO-->>F: 201 { id } + Location
    else código repetido no produto
        BO-->>F: 409 CONFLITO
    else campos (código, módulos sem CORE, limites)
        BO-->>F: 400 VALIDACAO + errors
    end
    S->>F: Editar (aviso: muda N empresas)
    F->>BO: GET /api/v1/planos/{id}
    BO-->>F: 200 (com versao e licencas)
    F->>BO: PUT /api/v1/planos/{id} (com versao)
    BO-->>F: 204 ou 409 CONFLITO (versão desatualizada)
    Note over BO: módulos ou limites mudaram → ConfiguracaoTenantAlterada para cada empresa do plano
    S->>F: Módulos da empresa (aba na empresa)
    F->>BO: GET /api/v1/empresas/{id}/modulos?produto=TARSYSBOT
    BO-->>F: 200 [módulos com ligado e origem] ou 422 (sem licença)
    S->>F: Ligar BOT.CAMPANHAS
    F->>BO: PUT /api/v1/empresas/{id}/modulos/BOT.CAMPANHAS { ligado: true }
    BO-->>F: 204
    S->>F: Voltar ao plano
    F->>BO: DELETE /api/v1/empresas/{id}/modulos/BOT.CAMPANHAS
    BO-->>F: 204
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Catálogo | `lista` / `vazia` / `carregando` | Abas ou filtro por produto e por situação. Linha: código, nome, situação (selo), número de licenças, botões da tabela acima |
| Novo plano | `editando` / `enviando` / `erro-campos` | Produto (trava depois de escolher, recarrega os módulos), código, nome, descrição, módulos em checkboxes na ordem do catálogo (CORE marcado e travado), quatro campos de limite com placeholder "sem limite" |
| Editar | `editando` / `enviando` / `conflito-versao` | Igual ao novo, com produto e código só leitura. Aviso fixo quando `licencas > 0`: "Alterar módulos ou limites muda na hora a configuração de N empresas." Em 409 de versão: "Este plano foi alterado por outra pessoa. Recarregue." com **Recarregar** |
| Detalhe | `carregado` | Módulos, limites ("sem limite" nos ausentes), parâmetros com valor no plano (link para [17](17-staff-parametros.md)), número de licenças |
| Arquivar | `confirmar` | "Arquivar o plano BOT_INICIAL? Ele some das opções de licença nova; as N licenças atuais continuam nele." |
| Módulos da empresa | `lista` / `sem-licenca` | Seletor de produto; uma linha por módulo com interruptor (ligado), selo da origem e **Voltar ao plano** nas exceções. CORE sem interruptor. Em 422 (sem licença): "A empresa não tem licença ativa do TarsysBot." |

## Endpoints

### `GET /api/v1/produtos/{produto}/modulos`

`produto`: `CRM` ou `TARSYSBOT` (outro → 400).

```json
[
  { "codigo": "BOT.CORE", "nome": "Núcleo", "ordem": 1 },
  { "codigo": "BOT.ATENDIMENTO", "nome": "Atendimento", "ordem": 2 },
  { "codigo": "BOT.AUTOMACOES", "nome": "Automações", "ordem": 3 },
  { "codigo": "BOT.CAMPANHAS", "nome": "Campanhas", "ordem": 4 },
  { "codigo": "BOT.FLUXOS", "nome": "Fluxos", "ordem": 5 }
]
```

### `GET /api/v1/planos?produto=&situacao=`

Filtros opcionais: `produto` (`CRM`, `TARSYSBOT`), `situacao` (`Ativo`, `Arquivado`). Ordem: produto e código.

```json
[
  { "id": "0193c0a1-...", "produto": "TARSYSBOT", "codigo": "BOT_INICIAL", "nome": "Bot inicial", "situacao": "Ativo", "licencas": 3, "precoMensal": 14990 }
]
```

### `POST /api/v1/planos`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `produto` | string | sim | `CRM` ou `TARSYSBOT` | `"TARSYSBOT"` |
| `codigo` | string | sim | `^[A-Z][A-Z0-9_]{1,49}$`; único no produto | `"BOT_INICIAL"` |
| `nome` | string | sim | 1 a 100 | `"Bot inicial"` |
| `descricao` | string \| null | não | até 500 | `"Para começar"` |
| `modulos` | string[] | sim | módulos do produto, com o CORE | `["BOT.CORE", "BOT.AUTOMACOES"]` |
| `limites` | objeto | não | chaves do catálogo, inteiros ≥ 0; ausente = sem limite | `{ "MaxUsuarios": 2, "MaxInstancias": 1 }` |

```json
{ "produto": "TARSYSBOT", "codigo": "BOT_INICIAL", "nome": "Bot inicial", "descricao": null,
  "modulos": ["BOT.CORE", "BOT.AUTOMACOES"], "limites": { "MaxUsuarios": 2, "MaxInstancias": 1 } }
```

Resposta **201** com `Location: /api/v1/planos/{id}` e `{ "id": "..." }`.

### `GET /api/v1/planos/{id}`

```json
{
  "id": "0193c0a1-...", "produto": "TARSYSBOT", "codigo": "BOT_INICIAL", "nome": "Bot inicial", "situacao": "Ativo",
  "licencas": 3, "descricao": null,
  "modulos": ["BOT.AUTOMACOES", "BOT.CORE"],
  "limites": { "MaxInstancias": 1, "MaxUsuarios": 2 },
  "parametros": [ { "chave": "bot.envios.bloqueioPercentual", "valor": 120 } ],
  "versao": "48211",
  "precoMensal": 14990
}
```

`precoMensal` (centavos; nulo = sem preço) também vem na lista. Para mudar, use `PUT /api/v1/planos/{id}/preco` ([18](18-staff-precos-e-extras.md)) **[Definido na 008]**.

`licencas` = licenças não canceladas no plano (é o N do aviso). `parametros` = valores gravados no plano ([17](17-staff-parametros.md)).

### `PUT /api/v1/planos/{id}`

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `nome` | string | sim | 1 a 100 |
| `descricao` | string \| null | não | até 500 |
| `modulos` | string[] | sim | como no POST |
| `limites` | objeto | sim | o objeto **completo**: chave ausente = sem limite (para tirar um limite, não mande a chave) |
| `versao` | string | sim | a `versao` lida no detalhe |

Resposta **204**.

### `POST /api/v1/planos/{id}/{acao}`

`acao`: `arquivar` ou `reativar` (outro → 404). Sem corpo. Resposta **204**.

### `GET /api/v1/empresas/{id}/modulos?produto=`

`produto` obrigatório: `CRM` ou `TARSYSBOT`. Todos os módulos do produto, na ordem do catálogo:

```json
[
  { "codigo": "BOT.CORE", "nome": "Núcleo", "ligado": true, "origem": "Plano" },
  { "codigo": "BOT.ATENDIMENTO", "nome": "Atendimento", "ligado": false, "origem": "ForaDoPlano" },
  { "codigo": "BOT.AUTOMACOES", "nome": "Automações", "ligado": true, "origem": "Plano" },
  { "codigo": "BOT.CAMPANHAS", "nome": "Campanhas", "ligado": true, "origem": "LigadoPorExcecao" },
  { "codigo": "BOT.FLUXOS", "nome": "Fluxos", "ligado": false, "origem": "ForaDoPlano" }
]
```

### `PUT /api/v1/empresas/{id}/modulos/{modulo}`

Corpo `{ "ligado": true }` ou `{ "ligado": false }` (obrigatório). Cria ou substitui a exceção. Resposta **204**. O produto é avisado só se o módulo mudou de situação para a empresa.

### `DELETE /api/v1/empresas/{id}/modulos/{modulo}`

Remove a exceção (volta ao plano). Idempotente: **204** também sem exceção.

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Código fora do padrão; nome vazio; módulo de outro produto; sem o CORE; limite fora do catálogo ou negativo (`errors["limites.MaxXxx"]`); `versao` inválida; `produto` ou `situacao` fora da lista; `ligado` ausente | Mensagem embaixo do campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Plano, empresa ou módulo não existe; `acao` desconhecida | "Não encontrado." e volta |
| 409 | `CONFLITO` | Código repetido no produto; arquivar arquivado ou reativar ativo; `versao` desatualizada; duas exceções do mesmo módulo gravadas ao mesmo tempo | Use o `detail`; em versão desatualizada, **Recarregar** |
| 422 | `REGRA_NEGOCIO` | Desligar o `*.CORE`; exceção ou leitura de módulos sem licença não cancelada do produto | Não ofereça o interruptor do CORE; mostre o `detail` |

```json
{
  "type": "https://tarsys.com.br/erros/VALIDACAO",
  "title": "Dados inválidos",
  "status": 400,
  "instance": "/api/v1/planos",
  "code": "VALIDACAO",
  "correlationId": "01a24f0c2b7e4c1d9e8f7a6b5c4d3e2f",
  "errors": {
    "modulos": ["Todo plano inclui o BOT.CORE."],
    "limites.MaxContatos": ["Limite desconhecido. Use MaxInstancias, MaxMensagensMes, MaxUnidades, MaxUsuarios."]
  }
}
```

## Situação

- **[Definido na 007]** Catálogo de planos (US1), licença com plano e configuração com módulos e limites efetivos (US2) e exceções de módulo (US4): implementados e testados.
- **[Definido na 007]** Editar módulos ou limites avisa cada empresa com licença não cancelada no plano; exceção avisa só a empresa, e só se o módulo mudou para ela.
- **[Em aberto]** Texto final do aviso de impacto ao editar o plano (proposta acima).
