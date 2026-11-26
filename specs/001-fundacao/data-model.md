# Data Model: Fundação do Backoffice (001)

Banco `tarsys_backoffice` (PostgreSQL). Nomes em PascalCase como no CRM; tipos do Postgres entre parênteses. Todas as datas em UTC (`timestamptz`). Migrações só aditivas (Art. VIII). Mapeamento por Fluent API (`IEntityTypeConfiguration<T>`).

## Schema `comum` (dono: `ComumDbContext`)

Os contextos de módulo mapeiam estas duas tabelas com `ExcludeFromMigrations()` para gravar na mesma transação ([research R3](research.md#r3-um-contexto-de-banco-por-módulo-na-mesma-transação)).

### Auditoria

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK, gerado no código (UUID v7, ordenável) |
| `OcorreuEm` | timestamptz | não | Hora do `SaveChanges` |
| `EmpresaId` | uuid | sim | Empresa da entidade, quando houver (não há na 001) |
| `UsuarioId` | uuid | sim | `AcessoId` de quem fez; nulo = sistema |
| `UsuarioNome` | varchar(150) | não | Nome de quem fez, ou `sistema` |
| `Ator` | jsonb | sim | Claim `act` do modo suporte (a partir da 006) |
| `Entidade` | varchar(150) | não | Nome do tipo, ex.: `Gestao.ParametroValor` |
| `EntidadeId` | varchar(100) | não | Chave da entidade como texto |
| `Acao` | varchar(20) | não | `Criado`, `Alterado`, `Removido` |
| `Antes` | jsonb | sim | Valores antes (nulo em `Criado`), **sem campos sensíveis** |
| `Depois` | jsonb | sim | Valores depois (nulo em `Removido`), **sem campos sensíveis** |
| `CorrelationId` | varchar(64) | não | Do request ou do job |

Índices: (`Entidade`, `EntidadeId`, `OcorreuEm`); (`EmpresaId`, `OcorreuEm`); (`OcorreuEm`).
Regras: só inserção, nunca alteração. Guardada por no mínimo 6 meses (FR-012b); sem limpeza na 001.

### OutboxMensagem

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK = `eventId` enviado no header (UUID v7) |
| `Tipo` | varchar(20) | não | `Webhook` ou `Email` |
| `Destino` | varchar(50) | não | Webhook: produto (`CRM`, `TARSYSBOT`, ou `TESTE` nos testes); E-mail: `SMTP` |
| `EventType` | varchar(100) | sim | Só webhook, ex.: `AcessoRevogado` |
| `Versao` | int | sim | Só webhook |
| `EmpresaId` | uuid | sim | Tenant do evento |
| `Conteudo` | text | não | Webhook: JSON do evento. E-mail: **cifrado** com Data Protection (FR-016a) |
| `CorrelationId` | varchar(64) | não | Propagado no header |
| `CriadoEm` | timestamptz | não | |
| `Status` | varchar(20) | não | `Pendente` → `Entregue` ou `Falhou` |
| `Tentativas` | int | não | Padrão 0 |
| `ProximaTentativaEm` | timestamptz | não | Igual a `CriadoEm` no início |
| `BloqueadoAte` | timestamptz | sim | Reserva do worker ([R6](research.md#r6-outbox-gravação-worker-e-trava-entre-instâncias)) |
| `BloqueadoPor` | varchar(100) | sim | Instância que reservou |
| `ProcessadoEm` | timestamptz | sim | Quando virou `Entregue` ou `Falhou` |
| `UltimoErro` | varchar(1000) | sim | Código HTTP ou mensagem técnica, **sem conteúdo** |

Índices: parcial (`ProximaTentativaEm`) `WHERE Status = 'Pendente'` (fila); (`Status`, `ProcessadoEm`) (limpeza e métrica).

**Transições:**

```
Pendente --2xx--------------------------> Entregue
Pendente --4xx exceto 408/429-----------> Falhou
Pendente --5xx/408/429/timeout/rede----> Pendente (Tentativas+1, ProximaTentativaEm = agora + 1m/5m/15m/1h/6h)
Pendente --5ª falha---------------------> Falhou
Pendente --destino não configurado------> Pendente (log de aviso; não conta tentativa)
Entregue --30 dias (limpeza)-----------> apagado
Falhou   --(reenvio manual na 004)-----> Pendente
```

## Schema `gestao` (dono: `GestaoDbContext`)

### ParametroDefinicao

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK; fixo no seed (`HasData`) |
| `Chave` | varchar(150) | não | Única. Formato `^[a-z]+(\.[A-Za-z0-9]+)+$`, ex.: `auth.bloqueio.tentativas` |
| `Tipo` | varchar(20) | não | `bool`, `int`, `decimal`, `string`, `enum`, `json` |
| `ValorPadrao` | jsonb | não | Valor no nível Sistema; preserva o comportamento atual (Art. IV) |
| `Modulo` | varchar(50) | não | Módulo dono, ex.: `BACKOFFICE.AUTH` |
| `EscoposPermitidos` | varchar(20)[] | não | Subconjunto de `Sistema`, `Plano`, `Empresa`, `Unidade` (na 001 só `Sistema`, `Empresa`) |
| `Descricao` | varchar(500) | não | |
| `Minimo` | numeric | sim | Para `int` e `decimal` |
| `Maximo` | numeric | sim | Para `int` e `decimal` |
| `ValoresPermitidos` | jsonb | sim | Para `enum` |
| `SomenteStaff` | boolean | não | `true` para todos os `auth.*` (Art. IV) |

Regras: `ValorPadrao` dentro de `Minimo`–`Maximo`. Definição não é apagada.

### ParametroValor

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK |
| `DefinicaoId` | uuid | não | FK → `ParametroDefinicao` (mesmo schema) |
| `Escopo` | varchar(20) | não | Na 001: `Empresa` (o nível Sistema é o `ValorPadrao`) |
| `EscopoId` | uuid | não | `EmpresaId` (sem FK: `Empresa` nasce na 002) |
| `Valor` | jsonb | não | No tipo da definição, dentro da faixa |
| `AlteradoEm` | timestamptz | não | |

Índice único: (`DefinicaoId`, `Escopo`, `EscopoId`). Auditado pelo interceptor.

**Resolução** (FR-019): valor da empresa (`Escopo = Empresa`, `EscopoId = empresaId`) se existir; senão `ValorPadrao`. Chave inexistente → exceção.

### Seed (`HasData`) — `auth.*`, módulo `BACKOFFICE.AUTH`, escopos `Sistema, Empresa`, `SomenteStaff = true`

| Chave | Tipo | Padrão | Mín | Máx |
|---|---|---|---|---|
| `auth.tokenAcesso.minutos` | int | 10 | 5 | 15 |
| `auth.sessao.colaborador.maximoHoras` | int | 12 | 1 | 16 |
| `auth.sessao.colaborador.ociosoMinutos` | int | 120 | 5 | 240 |
| `auth.sessao.privilegiada.maximoHoras` | int | 12 | 1 | 12 |
| `auth.sessao.privilegiada.ociosoMinutos` | int | 30 | 5 | 60 |
| `auth.codigoEmail.validadeMinutos` | int | 10 | 5 | 15 |
| `auth.bloqueio.tentativas` | int | 5 | 3 | 10 |
| `auth.bloqueio.minutos` | int | 15 | 5 | 60 |
| `auth.senhaProvisoria.validadeHoras` | int | 72 | 1 | 168 |
| `auth.convite.validadeHoras` | int | 72 | 1 | 168 |
| `auth.senha.tamanhoMinimo` | int | 8 | 8 | 64 |
| `auth.suporte.duracaoMinutos` | int | 60 | 15 | 240 |

## Schema `identidade` (dono: `IdentidadeDbContext`)

Nenhuma tabela na 001: só o contexto, a conexão e a migração inicial vazia, para os testes de arquitetura da fronteira já valerem. As tabelas do Identity e do OpenIddict entram na 003.
