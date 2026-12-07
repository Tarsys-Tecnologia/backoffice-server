# Quickstart: validar a 007

## Automático

```powershell
dotnet build -warnaserror
dotnet format --verify-no-changes
dotnet test
```

Os testes que provam a feature (nomes em [tasks.md](tasks.md)):

- **"Pronto quando" (FR-028):** o staff cria o plano `BOT_INICIAL` (`BOT.CORE`, `BOT.AUTOMACOES`; `MaxUsuarios = 2`, `MaxInstancias = 1`), põe a licença Bot do piloto nele, liga a exceção `BOT.CAMPANHAS`, cria `bot.envios.bloqueioPercentual` e dá 120 no plano. O receptor de teste recebe `ConfiguracaoTenantAlterada`; o `bot-api` lê a configuração com os três módulos, `limites = { MaxInstancias: 1, MaxUsuarios: 2 }` e o parâmetro em 120, válida no schema `configuracao.v1`. Com dois acessos com o Bot, o Administrador recebe `422 LIMITE_LICENCA_ATINGIDO` ao liberar o terceiro e `GET /api/v1/empresa` mostra `vagasTotal = 2`.
- **Limites (FR-019–FR-024):** cada rota que libera produto (criar, acrescentar produto, reativar; Minha empresa e staff) e que cria ou reativa unidade recusa no limite; duas liberações simultâneas da última vaga → uma passa, a outra 422; baixar o limite não tira nada; sessão de suporte não conta.
- **Eventos (FR-026, research R10):** um teste por linha da tabela do R10 confere quem recebe e quem não recebe `ConfiguracaoTenantAlterada`.
- **Migração (FR-009, SC-004):** banco à parte com licenças em texto livre ("Trial", "trial", "Plano Básico 2", "2025"); depois da `AdicionarPlanos`, cada licença aponta para um plano legado com todos os módulos e sem limites; a configuração tem os mesmos módulos, limites e parâmetros; desce e sobe de novo.
- **Contrato (FR-029):** rotas de [`contracts/planos-parametros-api.openapi.yaml`](contracts/planos-parametros-api.openapi.yaml) contra o OpenAPI gerado; configuração e `TenantProvisionado` v2 contra `docs/contratos/`.
- **Sem regressão (SC-005):** a suíte da 001–006 continua verde.

## Manual, na homologação

Depois do deploy da branch no Render (o Lucas aplica; eu só oriento, [doc do Render](../../docs/processo/homologacao-render.md)). A migração roda na partida, como as anteriores.

1. `GET /api/v1/planos` (Scalar, token do staff): aparecem os planos legados criados a partir das licenças de homologação, com todos os módulos e sem limites.
2. `POST /api/v1/planos` com `BOT_INICIAL` e `PUT /api/v1/licencas/{id}` da licença Bot da empresa de teste com `plano = BOT_INICIAL`.
3. `GET /api/v1/tenants/{id}/configuracao?produto=TARSYSBOT` com o token do `bot-api`: módulos e limites do plano.
4. Na área "Minha empresa" (ou pela API com o token do Administrador), liberar o Bot até passar do `MaxUsuarios`: `422 LIMITE_LICENCA_ATINGIDO`.
