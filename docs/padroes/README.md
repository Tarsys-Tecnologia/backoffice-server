# Padrões de código

O Backoffice segue os padrões do Tarsys CRM **por link, sem cópia** ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md)). [Lucas, 26/11]

| Padrão | Onde está |
|---|---|
| CQRS e controllers | [`crm-server/docs/padroes/cqrs-e-controllers.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/cqrs-e-controllers.md>) |
| Estrutura de pastas | [`crm-server/docs/padroes/estrutura-de-pastas.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/estrutura-de-pastas.md>) |
| Migrações | [`crm-server/docs/padroes/migracoes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/migracoes.md>) |
| Multi-tenancy | [`crm-server/docs/padroes/multi-tenancy.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/multi-tenancy.md>) |
| Testes | [`crm-server/docs/padroes/testes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/testes.md>) |

## O que o Backoffice faz diferente

Só o que muda em relação ao CRM (atualizado ao fim da feature 002).

- **Módulos:** dois módulos de negócio, `Identidade` e `Gestao`, mais `Comum` (auditoria e outbox), cada um com seu schema e seu contexto de banco, sem FK entre schemas ([ADR-0001](../adr/0001-monolito-modular-identidade-e-gestao.md)). As pastas de feature ficam dentro do módulo (definido na 001):

  | Projeto | Pastas |
  |---|---|
  | `src/Tarsys.Backoffice.Domain` | `Abstractions/` (Entity, Result, Error), `<Modulo>/<Agregado>/` (ex.: `Gestao/Parametros/`) |
  | `src/Tarsys.Backoffice.Application` | `Abstractions/` (CQRS e portas), `Behaviors/`, `Dispatching/`, `<Modulo>/Features/<Recurso>/<CasoDeUso>/`, `<Modulo>/<Recurso>/` (portas do módulo) |
  | `src/Tarsys.Backoffice.Infrastructure` | `Persistence/{Comum,Gestao,Identidade}/` (contexto, `Configurations/`, `Migrations/`), `Persistence/Conexao/`, `Persistence/Interceptors/`, `Outbox/`, `Email/`, `Parametros/`, `Seguranca/`, `Observabilidade/` |
  | `src/Tarsys.Backoffice.Api` | `Controllers/<Modulo>/`, `Middlewares/`, `Http/` (ResultToHttp, ProblemDetails, saúde), `Seguranca/` (esquemas de autenticação, políticas, `[AdministrativeAccess]`, `IUsuarioAtual` do request), `Workers/` (BackgroundService) |
  | `tests/` | `UnitTests`, `IntegrationTests` (`Infra/` com Postgres, Mailpit e o exemplo), `ArchitectureTests` |

- **Contexto de banco por módulo, uma transação:** os três contextos usam a mesma conexão do request; o decorator `Transacao` abre a transação e o `UnidadeDeTrabalho` grava todos no fim. Handler não chama `SaveChanges`. Auditoria (interceptor) e outbox (`ComumDbContext`) entram na mesma transação.
- **Unicidade pelo banco:** regra de "não pode repetir" (código da empresa, nome de unidade, licença vigente) tem índice único no banco. O handler ainda confere antes, para a mensagem amigável no caso comum; a corrida é resolvida pelo índice: o `UnidadeDeTrabalho` traduz a violação (Postgres `23505`) pelo **nome do índice** para um código do catálogo, registrado com `TraducaoUnicidade.Registro` na DI da Infrastructure. Índice novo que pode colidir em uso normal entra nesse registro (spec 002, research R2).
- **Concorrência otimista:** agregado editável pelo front tem `uint Versao` mapeado para a coluna de sistema `xmin` (`IsRowVersion`), exposto como `versao` (texto) nas leituras e exigido no `PUT`. O repositório aplica a versão recebida com `DefinirVersaoEsperada`; versão velha vira 409 `CONFLITO` no `UnidadeDeTrabalho` (research R4).
- **Regra que olha várias linhas do agregado** (ex.: "ao menos uma unidade ativa"): o repositório trava a raiz com `SELECT ... FOR UPDATE` ao carregar para alteração, para que duas alterações do mesmo agregado rodem em série.
- **Leitura:** queries usam uma porta de leitura no módulo (ex.: `IConsultasGestao`) com DTOs da Application; a implementação na Infrastructure projeta direto para DTO com `AsNoTracking`. Busca por texto com `ILIKE` escapa `%`, `_` e `\`.
- **Erros de validação:** `errors` usa o nome do campo como no JSON, em camelCase em cada parte (`contato.email`, `unidades[0]`).
- **O que depende de pacote do ASP.NET Core fica na API:** workers (`BackgroundService`), cifra (Data Protection), `HttpClient` tipado. A Infrastructure expõe a lógica e as portas (`ICifra`, `EntregadorWebhook`).
- **Retenção:** auditoria e registro de autenticação ficam no mínimo 6 meses, sem limpeza na 001 (FR-012b); outbox entregue é apagada depois de 30 dias (`Outbox:RetencaoEntreguesDias`).
- **Testes:** xUnit v3 no Microsoft Testing Platform (`dotnet test --solution Tarsys.Backoffice.sln`), AwesomeAssertions no lugar do FluentAssertions, cobertura com `coverlet.MTP`.
- **Tenant:** no Backoffice o tenant é a `Empresa` (`EmpresaId`), lida só da claim `tenant_id`. A API do staff é administrativa (`[AdministrativeAccess]`), sem filtro por empresa, e toda ação é auditada (Art. II).
- **Endpoints OIDC:** os controllers de `/connect/*` seguem o modelo do OpenIddict (passthrough). A regra (quem entra em qual produto, quais claims saem) fica em handlers testáveis, como em qualquer outro caso de uso (ADR-0012).
- **Fluxos para o front:** todo endpoint usado por um front tem o fluxo em [`docs/front/`](../front/README.md), no mesmo PR (Art. VII).
