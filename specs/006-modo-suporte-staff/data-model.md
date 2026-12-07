# Data Model: Modo suporte do staff

**Uma migração** no contexto da Identidade (`AdicionarSessaoSuporte`): tabela nova `identidade."SessaoSuporte"` e coluna nova `identidade."RegistroAutenticacao"."SessaoSuporteId"`. Nada muda em `gestao` nem em `comum`.

## Entidade nova: `SessaoSuporte` (schema `identidade`, R1)

| Campo | Tipo | Regra |
|---|---|---|
| `Id` | uuid v7 | chave |
| `StaffAcessoId` | uuid | acesso `StaffTarsys` que abriu; FK para `identidade."Acesso"` (mesmo schema) |
| `StaffNome` | texto 200 | nome da pessoa do staff na abertura |
| `EmpresaId` | uuid | empresa cliente; **sem FK** (schema `gestao`, Art. III); nunca a `TARSYS` |
| `Produto` | texto 20 | `CRM` ou `TARSYSBOT` |
| `Motivo` | texto 500 | 10–500 caracteres depois do `Trim` |
| `IniciadaEm` | timestamptz | hora da abertura |
| `FimPrevisto` | timestamptz | `IniciadaEm` + `auth.suporte.duracaoMinutos` (Sistema) na abertura; não muda |
| `EncerradaEm` | timestamptz, nulo | só no encerramento antes do prazo |
| `EncerradaPorAcessoId` | uuid, nulo | staff que encerrou (Q4); nulo no encerramento por revogação |
| `EncerradaPorNome` | texto 200, nulo | nome de quem encerrou, na hora |
| `MotivoEncerramento` | texto 30, nulo | `Manual` ou `AcessoDoStaffRevogado` |
| `Versao` | `xmin` | concorrência otimista (dois encerramentos ao mesmo tempo → um ganha, o outro 409) |

**Índices:** `(EmpresaId, IniciadaEm desc)`; `(StaffAcessoId, EmpresaId, Produto)`.

### Situação (calculada, FR-006)

```text
              Encerrar (Manual | AcessoDoStaffRevogado)
   ┌───────┐ ───────────────────────────────────────────▶ ┌───────────┐
   │ Ativa │                                              │ Encerrada │
   └───────┘ ── agora ≥ FimPrevisto ──▶ ┌──────────┐      └───────────┘
                                        │ Expirada │
                                        └──────────┘
```

- `Ativa`: `EncerradaEm` nulo e `agora < FimPrevisto`.
- `Expirada`: `EncerradaEm` nulo e `agora ≥ FimPrevisto` (o fim mostrado é o `FimPrevisto`).
- `Encerrada`: `EncerradaEm` preenchido.
- `Encerrar` fora de `Ativa` → `CONFLITO` (409).

## Entidade alterada: `RegistroAutenticacao` (R7)

| Mudança | Detalhe |
|---|---|
| Coluna `SessaoSuporteId` | uuid, nulo; preenchida nos eventos de suporte |
| Enum `EventoAutenticacao` | + `SuporteAberto`, `SuporteEncerrado`, `SuporteEntrada`, `SuporteRecusado` (gravado como texto, coluna de 40 já comporta) |

## Entidades usadas (já existem)

| Entidade | Schema | Uso na 006 |
|---|---|---|
| `Acesso`, `Pessoa` | `identidade` | o staff (cargo, situação, nome, usuário) |
| `SessaoLogin` | `identidade` | sessão do staff no navegador; base do token de suporte (ocioso, máximo, `amr`) |
| Tabelas do OpenIddict | `identidade` | código, refresh e autorização dos tokens de suporte; claim interna `suporte_sessao_id` |
| `Empresa`, `Licenca` | `gestao` | lidas pela `IGestaoConsulta` (+ `EmpresasAsync(ids)` para a lista) |
| `Auditoria`, `OutboxMensagem` | `comum` | auditoria de abrir/encerrar; `AcessoRevogado` do encerramento |
| `ParametroDefinicao` | `gestao` | `auth.suporte.duracaoMinutos` (seed da 001) |

## Tipos novos da Application (não persistidos)

| Tipo | Conteúdo |
|---|---|
| `AbrirSessaoSuporteCommand` | `StaffAcessoId`, `EmpresaId`, `Produto`, `Motivo` → `SessaoSuporteDto` |
| `EncerrarSessaoSuporteCommand` | `SessaoId`, `StaffAcessoId` → sem corpo (204) |
| `ListarSessoesSuporteQuery` / `ObterSessaoSuporteQuery` | filtros e paginação (R8) → `PaginaSessoesSuporteDto` / `SessaoSuporteDto` |
| `SessaoSuporteDto` | campos da FR-017 + `urlEntrada` (R3) |
| `DadosToken.Suporte` | `SessaoSuporteId`, `StaffAcessoId`, `StaffNome` (R4, R5) |
| `EmitirTokenCommand.SuporteSessaoId` | opcional (R4) |
| `MotivoRevogacao` | sem valor novo; a `RevogacaoSessoes` encerra as sessões de suporte quando o acesso é `StaffTarsys` (R6) |

## Contrato de evento alterado

`AcessoRevogado` v1: `motivo` ganha `SuporteEncerrado` (aditivo, [Lucas, Q2]). Para esse motivo, `acessoId` é o acesso do staff e `tenantId` é a empresa cliente.
