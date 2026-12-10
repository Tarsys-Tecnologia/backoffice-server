# Data Model: Cobrança e gateway de pagamento

Schema `gestao`, migração única `AdicionarCobranca` (research R16). Dinheiro sempre em **centavos** (`bigint`), moeda BRL implícita. Datas de vencimento e ciclo são `date` no fuso da empresa; instantes são `timestamptz`. Toda entidade nova é auditada pelo interceptor da 001.

## Plano (alterado, 007)

| Campo | Tipo | Regra |
|---|---|---|
| `PrecoMensal` | `bigint` nulo | ≥ 0; nulo = sem preço (licenças dele não geram fatura) |

`Plano.DefinirPreco(long? centavos)`; vale para a próxima fatura de cada licença (FR-001).

## PrecoExtra (novo)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | `uuid` | v7 |
| `Produto` | `text` | `CRM` ou `TARSYSBOT` |
| `Tipo` | `text` | `Limite` ou `Modulo` |
| `Item` | `text` | chave do `CatalogoLimites` (Limite) ou código de `Modulo` do mesmo produto (Modulo) |
| `PrecoUnitario` | `bigint` | ≥ 0 |
| `AlteradoEm` | `timestamptz` | |

Único `(Produto, Tipo, Item)`. O catálogo do produto é trocado inteiro (`PrecosExtras.Substituir(produto, itens)`), com validação de item e preço.

## Licenca (alterada)

| Campo | Tipo | Regra |
|---|---|---|
| `DiaVencimento` | `smallint` nulo | 1–31; gravado na primeira ativação paga (R3) |
| `ProximoVencimento` | `date` nulo | próximo vencimento a gerar; nulo = sem ciclo |
| `Isenta` | `boolean` default `false` | |
| `IsentaAte` | `date` nulo | nulo com `Isenta = true` = sem fim |
| `MotivoIsencao` | `text` nulo | obrigatório com `Isenta` (3–200) |
| `MotivoSuspensao` | `text` nulo | `Staff` ou `Inadimplencia`; só com `Status = Suspensa` |

Métodos novos: `IniciarCiclo(dia, primeiroVencimento)`, `AvancarCiclo()`, `Isentar(motivo, ate)`, `RemoverIsencao()`, `SuspenderPorInadimplencia(agora)`; `Aplicar(Suspender)` pelo staff grava `Staff`; `Aplicar(Reativar)` limpa o motivo. `EstaIsenta(hoje)`.

## Fatura (nova, agregado)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | `uuid` | v7; vai como `external_reference` ao gateway |
| `EmpresaId` | `uuid` | FK `Empresa` |
| `LicencaId` | `uuid` | FK `Licenca` (uma fatura = uma licença, Q9) |
| `Produto` | `text` | cópia da licença, para filtro |
| `CicloInicio` / `CicloFim` | `date` | |
| `Vencimento` | `date` | muda com prorrogação |
| `VencimentoOriginal` | `date` | |
| `Situacao` | `text` | `Aberta`, `Vencida`, `Paga`, `Cancelada` |
| `Total` | `bigint` | Σ itens, > 0 |
| `Conferir` | `boolean` | aviso com valor diferente (FR-011) |
| `MotivoConferencia` | `text` nulo | |
| `LembretesEnviados` | `smallint` | bits: 1 = D+1, 2 = D+N |
| `CriadaEm`, `PagaEm`, `CanceladaEm` | `timestamptz` | |
| `MotivoCancelamento`, `MotivoProrrogacao` | `text` nulo | |
| `Versao` | `xmin` | concorrência das ações do staff |

Único `(LicencaId, CicloInicio)`. Índices por `(EmpresaId, Vencimento)` e `(Situacao, Vencimento)`.

Transições (`Fatura.Aplicar`): `Aberta → Vencida | Paga | Cancelada`; `Vencida → Paga | Cancelada`; `Prorrogar(novaData, motivo)` só em `Aberta`/`Vencida`, data > hoje, volta a `Aberta`; final → `CONFLITO`.

### ItemFatura

| Campo | Tipo | Regra |
|---|---|---|
| `FaturaId` + `Ordem` | PK | |
| `Tipo` | `text` | `Plano` ou `Extra` |
| `Descricao` | `text` | ex.: "Plano BOT_INICIAL", "Número extra (MaxInstancias) × 2" |
| `Quantidade` | `int` | ≥ 1 |
| `PrecoUnitario`, `Total` | `bigint` | `Total = Quantidade × PrecoUnitario` |

### CobrancaGateway

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | `uuid` | v7; chave de idempotência no gateway |
| `FaturaId` | `uuid` | FK |
| `Provedor` | `text` | `MercadoPago` |
| `IdExterno` | `text` | id da order |
| `CodigoPix` | `text` | copia-e-cola |
| `QrBase64` | `text` nulo | imagem do QR, quando o gateway mandar |
| `Valor` | `bigint` | total da fatura no momento |
| `ExpiraEm` | `timestamptz` | |
| `Situacao` | `text` | `Pendente`, `Paga`, `Expirada`, `Cancelada` |
| `CriadaEm` | `timestamptz` | |

Único `(Provedor, IdExterno)`. No máximo uma `Pendente` não expirada por fatura (regra no agregado).

### PagamentoFatura

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | `uuid` | v7 |
| `FaturaId` | `uuid` | FK |
| `Forma` | `text` | `Gateway` ou `Manual` |
| `Provedor`, `IdExterno` | `text` nulo | só `Gateway`; único `(Provedor, IdExterno)` (idempotência) |
| `Valor` | `bigint` | |
| `PagoEm` | `timestamptz` | |
| `Observacao` | `text` nulo | obrigatória em `Manual` (3–500) |
| `RegistradoPor` | `uuid` nulo | acesso do staff na baixa manual |

## Parâmetros (seed, 001)

Módulo `BACKOFFICE.COBRANCA`, escopos `Sistema | Empresa`: `cobranca.antecedenciaDias` (5, 1–28), `cobranca.toleranciaDias` (7, 0–60), `cobranca.lembreteDias` (3, 1–30), `cobranca.diasPrimeiroVencimento` (3, 0–30).

## Funções puras (Domain)

- `Mensalidade.Calcular(plano, sobrescrita, ligadosPorExcecao, precosExtras)` → `(Itens, Avisos)` (R2).
- `Ciclos.Proximo(dia, depoisDe)`, `Ciclos.DataGeracao(vencimento, antecedencia)`, `Ciclos.Hoje(agora, fuso)` (R3).
- `Inadimplencia.DeveSuspender(vencimento, hoje, tolerancia)` e `Inadimplencia.SuspensaoPrevistaEm(vencimento, tolerancia)`.
- `AvisoMercadoPago.Manifesto(...)` / `Autentico(...)` (Infrastructure, puro, testado em unitário) (R7).

## Migração `AdicionarCobranca`

- `AddColumn`: `Plano.PrecoMensal`; seis colunas da `Licenca` (cinco nulas, `Isenta` com default `false`).
- `CreateTable`: `PrecoExtra`, `Fatura`, `ItemFatura`, `CobrancaGateway`, `PagamentoFatura`, com FKs `Restrict` (itens, cobranças e pagamentos em cascata da fatura).
- `InsertData`: quatro `ParametroDefinicao` `cobranca.*`.
- SQL de dados: `update gestao."Licenca" set "MotivoSuspensao" = 'Staff' where "Status" = 'Suspensa';`
- `Down`: desfaz na ordem inversa. Teste: sobe, confere (colunas, seed, licença suspensa com motivo), desce, sobe.
