# Data Model: Cadastro mínimo do staff (002)

Schema `gestao` (contexto `GestaoDbContext`). Migração nova, só aditiva (Art. VIII). Datas em UTC.

## Empresa (raiz do agregado)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK, UUID v7; é o `TenantId` dos produtos (ADR-0008) |
| `Codigo` | varchar(20) | não | `^[A-Z0-9]{3,20}$` depois de normalizado para maiúsculas; **índice único** `IX_Empresa_Codigo`; nunca muda |
| `Nome` | varchar(150) | não | 1 a 150 |
| `NomeFantasia` | varchar(150) | sim | |
| `Documento` | varchar(14) | sim | CPF (11 dígitos) ou CNPJ (14, numérico ou alfanumérico), sem pontuação, dígitos verificadores válidos (research R6) |
| `ContatoNome` | varchar(150) | sim | |
| `ContatoEmail` | varchar(254) | sim | E-mail válido |
| `ContatoTelefone` | varchar(20) | sim | Dígitos e `+`, 10 a 20 caracteres |
| `FusoHorario` | varchar(64) | não | Id IANA válido; padrão `America/Araguaina` |
| `Segmento` | varchar(100) | sim | Só relatório (Art. I) |
| `Status` | varchar(20) | não | `Ativa` ou `Desativada` (desativação na 004) |
| `CriadaEm` | timestamptz | não | |
| `xmin` | xid | — | Token de concorrência (coluna de sistema; exposto como `versao`) |

## Unidade (dentro de Empresa)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK, UUID v7; o mesmo id nos produtos |
| `EmpresaId` | uuid | não | FK → `Empresa` (mesmo schema) |
| `Nome` | varchar(100) | não | 1 a 100; único por empresa sem diferenciar maiúsculas **[Proposta]** (`IX_Unidade_EmpresaId_NomeNormalizado`) |
| `NomeNormalizado` | varchar(100) | não | `Nome` em minúsculas, para o índice |
| `Ativa` | boolean | não | Padrão `true` |
| `CriadaEm` | timestamptz | não | |

Regra do agregado: sempre ao menos uma unidade ativa (criar com ≥ 1; não desativar a última ativa → `REGRA_NEGOCIO`).

## ProdutoTarsys (catálogo, seed)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Codigo` | varchar(20) | não | PK: `BACKOFFICE`, `CRM`, `TARSYSBOT` |
| `Nome` | varchar(100) | não | "Backoffice", "Tarsys CRM", "TarsysBot" |
| `Licenciavel` | boolean | não | `false` só para `BACKOFFICE` (FR-011) |

## Licenca (agregado)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK, UUID v7 |
| `EmpresaId` | uuid | não | FK → `Empresa` |
| `Produto` | varchar(20) | não | FK → `ProdutoTarsys.Codigo`; precisa ser licenciável |
| `Plano` | varchar(100) | não | Texto livre até a 007 |
| `Status` | varchar(20) | não | `Trial`, `Ativa`, `Suspensa`, `Cancelada` |
| `ValidaDe` | timestamptz | não | |
| `ValidaAte` | timestamptz | sim | Nulo = sem fim; se informado, > `ValidaDe` |
| `CriadaEm` | timestamptz | não | |
| `AlteradaEm` | timestamptz | não | |
| `xmin` | xid | — | Concorrência |

Índice único parcial `IX_Licenca_Vigente` em (`EmpresaId`, `Produto`) `WHERE "Status" <> 'Cancelada'`.

**Transições** (FR-010, research R3):

```
Trial ----ativar----> Ativa
Trial ----suspender-> Suspensa
Ativa ----suspender-> Suspensa
Suspensa --reativar-> Ativa
Trial|Ativa|Suspensa --cancelar--> Cancelada (final)
qualquer outra -> 409 CONFLITO
```

## Seed (`HasData`, ids fixos)

- `ProdutoTarsys`: os 3 produtos.
- `Empresa` `TARSYS` ("Tarsys Tecnologia", fuso `America/Araguaina`, `Ativa`) com a unidade "Matriz". Sem licença.

## Auditoria

Todas as entidades acima entram em `comum.Auditoria` pelo interceptor da 001 (`Gestao.Empresa`, `Gestao.Unidade`, `Gestao.Licenca`). Nenhum campo sensível (o documento e o contato são dados comerciais, auditados normalmente, nunca logados).
