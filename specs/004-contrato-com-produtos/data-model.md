# Data Model: Contrato com os produtos

Uma tabela nova; o resto é comportamento novo em entidades que já existem. Migração só aditiva (Art. VIII).

## Novo

### `gestao.Modulo` (research R5)

| Campo | Tipo | Regra |
|---|---|---|
| `Codigo` | `varchar(40)` PK | `^(CRM|BOT)\.[A-Z_]+$` |
| `Produto` | `varchar(20)` FK → `gestao.ProdutoTarsys.Codigo` | `CRM` ou `TARSYSBOT` |
| `Nome` | `varchar(100)` | obrigatório |
| `Ordem` | `int` | ordem de exibição |

Seed na migração `AdicionarModulosProduto`: `CRM.CORE`, `CRM.VENDA_RAPIDA`, `CRM.IMPORTACAO`, `CRM.FUNIL`, `CRM.INTERACOES`; `BOT.CORE`, `BOT.ATENDIMENTO`, `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.FLUXOS`. Sem tela e sem API nesta feature. Mudanças estruturais não são auditadas (é catálogo).

## Alterado (sem coluna nova)

### `gestao.Empresa`

- Ações novas: `Desativar()` (`Ativa → Desativada`) e `Reativar()` (`Desativada → Ativa`); na situação pedida → `REGRA_NEGOCIO`. A empresa TARSYS (`IGestaoConsulta.IdEmpresaTarsys`) não pode ser desativada.
- Com `Desativada`: recusa incluir unidade (`REGRA_NEGOCIO`); registrar licença e criar acesso também recusam (nos handlers).

```text
Ativa ──desativar──▶ Desativada
  ▲                      │
  └──────reativar────────┘
```

### `comum.OutboxMensagem`

- Transição nova: `Falhou ──reenviar──▶ Pendente` (tentativas = 0, próxima tentativa = agora, mesmo `Id`). Nenhuma outra situação aceita reenviar.

### `comum.Auditoria`

- Passa a receber registros explícitos (porta `IAuditoria`, research R10): `Outbox / Reenviar` (id ou destino + quantidade) e `Empresa / Provisionar` (produto + `eventId`). A desativação e a reativação da empresa já são auditadas pela mudança da entidade.

## Leituras (não são tabelas)

### Configuração do produto (`ObterConfiguracaoQuery`)

| Campo do schema | Origem |
|---|---|
| `tenantId` | `Empresa.Id` |
| `produto` | parâmetro |
| `versao` / `ETag` | hash do conteúdo (R3) |
| `geradoEm` | relógio |
| `empresa.codigo/nome/fusoHorario` | `Empresa` |
| `empresa.ativa` | `Status == Ativa` |
| `licenca` | licença não cancelada do produto; se não houver, a cancelada mais recente (`CriadaEm`); `plano` = `Licenca.Plano` |
| `modulos` | `gestao.Modulo` do produto, por código |
| `limites` | `{}` (sem limite) |
| `parametros` | `ParametroDefinicao` com `Modulo` do produto + valor resolvido; `escoposPermitidos` com `Empresa → Tenant` |
| `unidades` | todas as unidades (`id`, `nome`, `ativa`), por nome |

### Eventos (payload, além do envelope da 001)

| Evento | Dados | Origem |
|---|---|---|
| `TenantProvisionado` v2 | `empresa{codigo,nome,fusoHorario}`, `licenca{produto,plano,status,validaDe,validaAte}`, `modulos[]`, `unidades[{id,nome,ativa}]` | entidades do handler (registro) ou leitura (reprovisionar) |
| `ConfiguracaoTenantAlterada` v1 | `produto`, `alteradoEm` | handler |
| `AcessoRevogado` v1 | `acessoId`, `revogadoEm` (sem fração), `motivo` | `IRevogacaoSessoes` (R6) |

## Regras de quem recebe

| Operação | Evento | Produtos |
|---|---|---|
| Registrar licença | `TenantProvisionado` | o da licença |
| Reprovisionar | `TenantProvisionado` | o pedido (licença `Trial` ou `Ativa`, empresa ativa) |
| Editar empresa; desativar/reativar empresa; criar, renomear, desativar, reativar unidade | `ConfiguracaoTenantAlterada` | todos com licença não cancelada |
| Editar licença; ativar, suspender, reativar, cancelar licença | `ConfiguracaoTenantAlterada` | o da licença |
| Valor de parâmetro de módulo de produto | `ConfiguracaoTenantAlterada` | o do módulo, se tiver licença não cancelada |
| Desativar/alterar acesso; senha provisória, redefinida ou trocada | `AcessoRevogado` | os produtos de cliente liberados no acesso antes da operação |
