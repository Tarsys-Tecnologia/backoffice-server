# Data model: Login único (003)

Schema `identidade` (contexto `IdentidadeDbContext`), salvo onde indicado. Ids UUID v7 gerados pelo Backoffice. Nada de FK para `gestao` (ADR-0001): empresa e unidades são só ids, conferidos pela `IGestaoConsulta` (research R11). Datas em `timestamptz` (UTC).

## Pessoa (agregado)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK |
| `Nome` | varchar(120) | não | 1 a 120 |
| `Email` | varchar(254) | sim | Obrigatório se algum acesso da pessoa é Administrador, Gerente ou Staff; **não é único** (visão §7.1) |
| `EmailConfirmado` | boolean | não | Vira `true` ao aceitar o convite |
| `HashSenha` | varchar(200) | sim | Nulo até definir a senha (convite pendente). Hash do `PasswordHasher` (research R2) |
| `SenhaProvisoriaAte` | timestamptz | sim | Preenchido = a senha atual é provisória e vence nesta data; exige `TrocarSenha` |
| `DoisFatoresLigado` | boolean | não | Sempre `true` para cargos privilegiados (regra no domínio, pelo cargo do acesso); opcional para Colaborador com e-mail |
| `ErrosSeguidos` | int | não | Zera no acerto |
| `BloqueadaAte` | timestamptz | sim | Bloqueio temporário (FR-025) |
| `CriadaEm` | timestamptz | não | |
| `xmin` | xid | — | Concorrência |

Auditoria: pelo interceptor da 001, com `HashSenha` marcado `.Sensivel()` (nunca no antes/depois).

## Acesso (agregado)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK; é o `sub` do token |
| `PessoaId` | uuid | não | FK → `Pessoa` (mesmo schema) |
| `EmpresaId` | uuid | não | Id da `gestao.Empresa` (sem FK) |
| `Usuario` | varchar(30) | não | `^[a-z0-9._-]{3,30}$`; único por empresa: índice único `IX_Acesso_EmpresaId_Usuario` → `USUARIO_DUPLICADO` |
| `Situacao` | varchar(20) | não | `Pendente`, `Ativo`, `Desativado` |
| `Cargo` | varchar(20) | não | `StaffTarsys`, `Administrador`, `Gerente`, `Colaborador` |
| `CriadoEm`, `AlteradoEm` | timestamptz | não | |
| `xmin` | xid | — | Concorrência (`versao` na API do staff) |

Filhos (mesma transação do agregado):

- **AcessoUnidade** (`AcessoId`, `UnidadeId`) — PK composta. Vazio para `Administrador` e `StaffTarsys` (valem todas, `unidades = "*"` no token). Pelo menos uma para `Gerente` e `Colaborador`.
- **AcessoProduto** (`AcessoId`, `Produto` varchar(20)) — PK composta. `StaffTarsys` só `BACKOFFICE`; clientes só `CRM`/`TARSYSBOT` com licença não cancelada no momento da liberação.


**Transições:**

```
Pendente --ativar convite / primeira troca da senha provisória--> Ativo
Pendente|Ativo --desativar--> Desativado
Desativado --reativar--> Ativo (se a pessoa já tem senha) | Pendente (se não tem)
```

Regras do agregado (FR-031a): não desativar nem rebaixar o último `Administrador` ativo da empresa (conferido com a empresa travada, como o "ao menos uma unidade ativa" da 002); e-mail obrigatório para Administrador, Gerente e Staff. Toda mudança de cargo, unidades, produtos, usuário ou desativação → revoga as sessões (`SessoesRevogadas`).

## SessaoLogin

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK; vai no cookie `tarsys.sessao` e na claim interna `sessao_id` das autorizações OIDC |
| `AcessoId` | uuid | não | FK → `Acesso` |
| `EtapaPendente` | varchar(20) | sim | `CodigoEmail`, `TrocarSenha` ou nulo (concluída) |
| `Amr` | varchar(20) | não | `pwd` ou `pwd otp` |
| `IniciadaEm` | timestamptz | não | Base do máximo |
| `UltimaAtividadeEm` | timestamptz | não | Base do ocioso (atualizada em cada renovação) |
| `EncerradaEm` | timestamptz | sim | Logout, revogação ou expiração |
| `Ip`, `Navegador` | varchar(45), varchar(300) | sim | Do início |

## CodigoVerificacao

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK |
| `SessaoLoginId` | uuid | não | FK; um vivo por sessão |
| `HashCodigo` | varchar(64) | não | SHA-256 (sal = `Id`) |
| `ExpiraEm` | timestamptz | não | `auth.codigoEmail.validadeMinutos` |
| `Tentativas` | int | não | Máx. 5 |
| `EnviadoEm` | timestamptz | não | Reenvio só após 60 s |
| `UsadoEm` | timestamptz | sim | |

## TokenUsoUnico

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK |
| `AcessoId` | uuid | não | FK |
| `Finalidade` | varchar(20) | não | `Convite`, `RedefinicaoSenha` |
| `HashToken` | varchar(64) | não | SHA-256 do token do link; índice único |
| `ExpiraEm` | timestamptz | não | Convite: `auth.convite.validadeHoras`; redefinição: 1 h |
| `UsadoEm`, `InvalidadoEm` | timestamptz | sim | Reenvio invalida os anteriores |

## RegistroAutenticacao

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | uuid | não | PK |
| `OcorreuEm` | timestamptz | não | Índice |
| `Evento` | varchar(40) | não | `LoginSucesso`, `LoginFalha`, `CodigoEnviado`, `CodigoFalha`, `SenhaTrocada`, `SenhaRedefinida`, `ConviteAceito`, `SessaoRevogada`, `Saida`, `Bloqueio`, `TokenRenovacaoRecusada` |
| `Motivo` | varchar(40) | sim | Interno (ex.: `SenhaErrada`, `Bloqueada`, `AcessoDesativado`, `EmpresaInexistente`) |
| `EmpresaId`, `AcessoId` | uuid | sim | Quando identificados |
| `Ip` | varchar(45) | sim | |
| `Navegador` | varchar(300) | sim | User agent truncado |
| `CorrelationId` | varchar(64) | sim | |

Nunca senha, código, token, hash ou usuário digitado que não existe. Retenção mínima de 6 meses (sem limpeza na 003).

## OpenIddict (schema `identidade`)

Tabelas do `OpenIddict.EntityFrameworkCore` com chave `Guid`, renomeadas para `OidcAplicacao`, `OidcAutorizacao`, `OidcToken`, `OidcEscopo`. As autorizações guardam a claim `sessao_id`; os clientes são cadastrados na subida a partir da configuração (research R3).

## ChaveDataProtection (schema `comum`)

| Campo | Tipo | Nulo | Regra |
|---|---|---|---|
| `Id` | int | não | PK identidade |
| `NomeAmigavel` | varchar(100) | sim | |
| `Xml` | text | não | Elemento da chave, cifrado por certificado em Staging/Production (research R12) |

## Gestao (só leitura, pela `IGestaoConsulta`)

- Empresa por código normalizado (situação, id, fuso).
- Unidades da empresa (ids, ativas).
- Licença não cancelada por empresa e produto (status, validade).

## Migrações

`AdicionarIdentidade` (contexto Identidade: todas as tabelas acima e as do OpenIddict) e `AdicionarChavesDataProtection` (contexto Comum). Só aditivas.
