# Data Model: Planos, módulos, exceções e parâmetros

**Uma migração** no contexto da Gestao (`AdicionarPlanos`): tabelas novas `gestao."Plano"`, `gestao."PlanoModulo"` e `gestao."ModuloEmpresa"`; colunas novas `gestao."Licenca"."PlanoId"` (nula) e `gestao."Licenca"."LimitesSobrescritos"` (`jsonb`, default `'{}'`); SQL de dados que cria os planos legados e liga as licenças (research R4). Nada muda em `identidade` nem em `comum`. Tudo aditivo (Art. VIII); `Down` desfaz.

## Entidade nova: `Plano` (schema `gestao`, R1)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | uuid v7 | chave (planos legados: `gen_random_uuid()`) |
| `Produto` | texto 20 | FK `ProdutoTarsys.Codigo`; só licenciável (`CRM`, `TARSYSBOT`) |
| `Codigo` | texto 50 | `^[A-Z][A-Z0-9_]{1,49}$`; único com `Produto`; imutável |
| `Nome` | texto 100 | obrigatório, `Trim` |
| `Descricao` | texto 500, nulo | |
| `Situacao` | texto 20 | `Ativo` ou `Arquivado` |
| `Limites` | `jsonb` | objeto `{ "MaxUsuarios": 2, ... }`; só chaves do `CatalogoLimites`; inteiros ≥ 0; `{}` = sem limite |
| `CriadoEm`, `AlteradoEm` | timestamptz | |
| `Versao` | `xmin` | concorrência otimista na edição (`versao` no pedido, como a licença) |

**Índices:** único `(Produto, Codigo)`; `(Produto, Situacao)`.

### `PlanoModulo`

| Campo | Tipo | Regra |
|---|---|---|
| `PlanoId` | uuid | FK `Plano` (cascade) |
| `Modulo` | texto 50 | FK `Modulo.Codigo`; mesmo produto do plano |

Chave `(PlanoId, Modulo)`. Todo plano tem o `*.CORE` do produto.

### Situação

```text
   ┌───────┐  arquivar  ┌───────────┐
   │ Ativo │ ─────────▶ │ Arquivado │
   └───────┘ ◀───────── └───────────┘
               reativar
```

- Arquivar ou reativar na mesma situação → `CONFLITO` (409).
- `Arquivado` não é escolhido para licença nova nem para troca (`REGRA_NEGOCIO`); quem já está nele continua.

## Entidade alterada: `Licenca` (R3)

| Campo novo | Tipo | Regra |
|---|---|---|
| `PlanoId` | uuid, **nulo no banco** | FK `Plano` (restrict); obrigatório no domínio; mesmo produto da licença |
| `LimitesSobrescritos` | `jsonb`, default `'{}'` | mesmo formato e catálogo do plano |

- `Plano` (texto, existente) passa a guardar o **código** do plano, sempre igual a `Plano.Codigo` (expand/contract: a coluna sai numa feature futura).
- `Registrar(empresaId, produto, plano, status, validaDe, validaAte, limites, agora)` e `Editar(plano, validaAte, limites, agora)` recebem a entidade `Plano`.

## Entidade nova: `ModuloEmpresa` (schema `gestao`, R5)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | uuid v7 | chave |
| `EmpresaId` | uuid | FK `Empresa` (mesmo schema) |
| `Modulo` | texto 50 | FK `Modulo.Codigo` |
| `Ligado` | bool | `true` = liga por cima do plano; `false` = desliga |
| `AlteradoEm` | timestamptz | |

**Índice:** único `(EmpresaId, Modulo)`. `*.CORE` com `Ligado = false` é recusado no domínio.

## Entidades existentes que mudam de uso

- **`Modulo`** (004): sem mudança; ganha leitura pela API.
- **`ParametroDefinicao`** (001): passa a ter definições `crm.*`/`bot.*` criadas pelo staff; métodos novos `Editar(descricao, valorPadrao, minimo, maximo, valoresPermitidos, escopos)` e `ConferirValores(valores)` (R7). Sem coluna nova.
- **`ParametroValor`** (001): passa a aceitar `Escopo = Plano` com `EscopoId = PlanoId` (sem FK: o escopo é polimórfico, como já era para Empresa). Sem coluna nova; o índice único `(DefinicaoId, Escopo, EscopoId)` já serve.

## Regras puras (Domain, sem banco)

```text
Limites.Efetivos(plano, sobrescrita)      = para cada chave do catálogo: sobrescrita ?? plano ?? (sem chave)
Modulos.Efetivos(doPlano, excecoes)       = ordenar((doPlano ∪ ligados) − desligados)
Parametros.Resolver(empresa, plano, padrao) = empresa ?? plano ?? padrao   (+ origem)
Vagas.Cabe(usadas, limite)                = limite is null || usadas + 1 <= limite
```

## Migração `AdicionarPlanos` (ordem)

1. `CreateTable Plano`, `PlanoModulo`, `ModuloEmpresa` (com índices e FKs).
2. `AddColumn Licenca.PlanoId` (nula) + FK + índice; `AddColumn Licenca.LimitesSobrescritos` (`jsonb not null default '{}'`).
3. SQL de dados (research R4): planos legados (um por produto e código derivado, todos os módulos, `Limites = '{}'`), `PlanoModulo` de cada um, `update Licenca set PlanoId, Plano = codigo`.
4. `Down`: `DropColumn` das duas colunas, `DropTable` das três tabelas (o texto em `Licenca.Plano` fica com o código).

O SQL gerado e o de dados são revisados no PR (Art. VIII); o teste sobe, confere os dados, desce e sobe de novo num banco à parte.
