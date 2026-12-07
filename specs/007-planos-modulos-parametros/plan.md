# Implementation Plan: Planos, módulos, exceções e parâmetros

**Branch**: `007-planos-modulos-parametros` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/007-planos-modulos-parametros/spec.md` (aprovada no G1 em 2026-12-07, Q1–Q7 A)

**Status**: G2 aprovado em 2026-12-07 (Lucas: "G2 aprovado e pode commitar"). Nenhum pacote novo. **Uma migração** (Gestao: `AdicionarPlanos`, com SQL de dados para os planos legados).

## Summary

Dá à licença o "o quê" e o "quanto":

- **Plano** (`gestao.Plano` + `PlanoModulo`): catálogo por produto com módulos incluídos e limites padrão (`jsonb`, catálogo fixo de quatro chaves, Q2); arquivar e reativar; editar vale na hora para todas as licenças (Q3) (R1, R2).
- **Licença com plano**: `PlanoId` e `LimitesSobrescritos` (expand/contract: a coluna texto `Plano` fica, com o código) (R3). Migração liga as licenças antigas a planos legados com todos os módulos e sem limites (Q1, R4).
- **Exceção de módulo** (`gestao.ModuloEmpresa`): liga ou desliga por empresa, nunca o `*.CORE` (R5). Catálogo de módulos fixo, só leitura (Q7, R6).
- **Parâmetros dos produtos**: definições `crm.*`/`bot.*` pela API do staff, valores nos escopos Plano e Empresa, resolução Empresa → Plano → Sistema (R7).
- **Limites aplicados**: `MaxUsuarios` nas três liberações de produto (criar, acrescentar, reativar; Minha empresa e staff, Q5) e `MaxUnidades` (menor entre as licenças, Q6) ao criar ou reativar unidade, com trava `pg_advisory_xact_lock` contra corrida; baixar o limite não tira nada (Q4); `vagasTotal` preenchido (R8, R9).
- **Configuração e eventos**: módulos, limites e parâmetros efetivos na configuração e no `TenantProvisionado`; `ConfiguracaoTenantAlterada` só para quem foi afetado (R10, R11).

Decisões em [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10 (SDK 10.0.404).

**Primary Dependencies**: as da 001–006 (EF Core + Npgsql, OpenIddict 7.10.0, FluentValidation, Scalar.AspNetCore). **Nenhum pacote novo.**

**Storage**: PostgreSQL. Migração `AdicionarPlanos` no `GestaoDbContext` ([data-model.md](data-model.md)): três tabelas, duas colunas (uma nula, uma com default) e SQL de dados revisado.

**Testing**: xUnit v3 + AwesomeAssertions + NSubstitute + Testcontainers (Postgres + Mailpit). `ReceptorWebhookFalso` (eventos), `ValidadorSchema` (configuração e `TenantProvisionado`), `OperacoesOpenApi` (contrato), cenários da 005 (Administrador e Gerente) e da 006 (sessão de suporte).

**Target Platform**: Linux (Docker). Homologação no Render (ADR-0013).

**Project Type**: web-service.

**Performance Goals**: a configuração ganha três leituras por chave (plano, exceções, valores do plano), sem N+1; a liberação de produto ganha uma trava e uma leitura de limites. Alteração de plano com centenas de empresas grava centenas de linhas na outbox numa transação (aceitável na escala do piloto).

**Constraints**:
- Nenhum produto recebe configuração diferente pela migração, além do `licenca.plano` (texto → código) (SC-004).
- Nenhuma rota de liberação passa do limite, nem em corrida (FR-022).
- `configuracao.v1` e `TenantProvisionado` v2 sem mudança de formato.

**Scale/Scope**: poucas dezenas de planos e definições; empresas na casa das centenas.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.* Resultado: **passa**, antes e depois do desenho.

- [x] **Art. I** Núcleo genérico: planos, limites, exceções e parâmetros são dados do catálogo; nenhuma regra por cliente no código. A exceção por empresa é dado, auditado.
- [x] **Art. II** Isolamento: exceções e valores de empresa só entram na configuração daquela empresa (teste com duas empresas no mesmo plano); a contagem de vagas é por empresa; as rotas novas são do staff (sem filtro por empresa, como toda a API do staff), e a Minha empresa só ganha `vagasTotal` da própria empresa.
- [x] **Art. III** Módulos: plano, exceção e parâmetros na Gestao; a Identidade lê os limites pela `IGestaoConsulta.LimitesAsync` e não conhece plano; FKs só dentro do schema `gestao`.
- [x] **Art. IV** Configuração: os parâmetros dos produtos passam a ser cadastráveis; os `auth.*` continuam só do staff e só Sistema/Empresa. Nenhum parâmetro novo do Backoffice. Limites são dados do plano, não `appsettings`.
- [x] **Art. V** Controllers finos + CQRS: um command ou query por rota; consultas por projeção `AsNoTracking`; regras nas entidades e nas funções puras do Domain.
- [x] **Art. VI** Test-first: domínio e funções puras em unitário; rotas, limites, concorrência, eventos, migração e "Pronto quando" em integração, antes do código, com o vermelho registrado no tasks.md.
- [x] **Art. VII** Contratos:
  - novo: [planos-parametros-api](contracts/planos-parametros-api.openapi.yaml), conferido contra o OpenAPI gerado;
  - `configuracao.v1` e `TenantProvisionado.v2`: só descrições (o conteúdo passa a ser real); testes de contrato da 004 continuam e ganham casos com plano e exceção;
  - `docs/contratos/erros.md`: `LIMITE_LICENCA_ATINGIDO` passa a ser usado (formato do `errors`);
  - aviso ao CRM e ao Bot (relatório do G5): `modulos` real, `MaxInstancias`/`MaxMensagensMes`, parâmetros `crm.*`/`bot.*`, `licenca.plano` = código;
  - fluxos do front: `16` e `17` novos; `00`, `09`, `10`, `11`, `12`, `13` e `README` ajustados.
- [x] **Art. VIII** Migração aditiva: tabelas novas, `PlanoId` nula, `LimitesSobrescritos` com default; a coluna `Licenca.Plano` fica (contract numa feature futura); SQL de dados revisado; teste sobe, confere, desce e sobe.
- [x] **Art. IX** Sem pacote novo.
- [x] **Art. X** Observabilidade: log estruturado do 422 de limite (empresa, produto, limite, usadas); auditoria de todas as entidades novas pelo interceptor da 001; nenhuma métrica nova.
- [x] **Art. XI** Segurança: só o staff mexe em catálogo, exceções e parâmetros; o limite não pode ser furado por corrida (trava); `detail` do 422 sem dado pessoal.
- [x] **Art. XII** Gates: G1 aprovado; G2 = este plano + tasks + analyze.

Mudanças na fundação:
- `Licenca.Registrar`/`Editar` recebem a entidade `Plano` (assinatura muda; os chamadores são os handlers da 002).
- `ParametroValor.Criar` aceita o escopo `Plano`; `ParametroDefinicao` ganha `Editar`.
- `IGestaoConsulta` ganha `LimitesAsync`; `IProdutosDaEmpresa` ganha as leituras do R10; `Error.Codigos` ganha `LimiteLicencaAtingido`.
- `RegrasAcesso` (005) ganha a conferência de vagas; `AvisosProdutos.ProvisionarAsync` (004) passa a usar os módulos efetivos; `ConsultaConfiguracao` (004) passa a resolver plano, exceções e parâmetros.
- Porta nova `ITravaLimites` (Application) sobre a conexão da transação (Infrastructure).
- Testes da 002/004 que criam licença com texto livre passam a criar o plano antes (helper); nenhuma asserção antiga muda.

## Project Structure

### Documentation (this feature)

```text
specs/007-planos-modulos-parametros/
├── spec.md · plan.md · research.md · data-model.md · quickstart.md
├── contracts/planos-parametros-api.openapi.yaml
├── checklists/requirements.md
└── tasks.md              # /speckit-tasks
```

### Source Code (repository root)

```text
src/Tarsys.Backoffice.Domain/Gestao/Planos/Plano.cs                                   # agregado (R1)
src/Tarsys.Backoffice.Domain/Gestao/Planos/CatalogoLimites.cs                         # catálogo fixo + Limites.Efetivos (R2)
src/Tarsys.Backoffice.Domain/Gestao/Licencas/Licenca.cs                               # PlanoId, sobrescrita (R3)
src/Tarsys.Backoffice.Domain/Gestao/Licencas/ModuloEmpresa.cs                         # exceção + Modulos.Efetivos (R5)
src/Tarsys.Backoffice.Domain/Gestao/Parametros/{ParametroDefinicao,ParametroValor,Resolucao}.cs  # Editar, escopo Plano, Resolver (R7)
src/Tarsys.Backoffice.Domain/Abstractions/Error.cs                                    # LIMITE_LICENCA_ATINGIDO
src/Tarsys.Backoffice.Application/Gestao/Features/Planos/                             # commands e queries de plano e módulos
src/Tarsys.Backoffice.Application/Gestao/Features/Licencas/Licencas.cs                # plano do catálogo, sobrescrita
src/Tarsys.Backoffice.Application/Gestao/Features/Modulos/ExcecoesModulo.cs           # PUT/DELETE/GET de exceções
src/Tarsys.Backoffice.Application/Gestao/Features/Parametros/                         # definições, valores, resolvidos
src/Tarsys.Backoffice.Application/Gestao/Features/Empresas/Unidades/Unidades.cs       # MaxUnidades (R9)
src/Tarsys.Backoffice.Application/Gestao/Produtos/AvisosProdutos.cs                   # destinatários do R10, provisionar efetivo
src/Tarsys.Backoffice.Application/Contratos/{IGestaoConsulta,ITravaLimites}.cs         # LimitesAsync, trava (R8)
src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/{Acessos,EmpresaDoAtor}.cs  # vagas, vagasTotal (R8)
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/...                           # mapeamentos, repositórios, consultas, migração
src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/ConsultaConfiguracao.cs       # efetivo (R11)
src/Tarsys.Backoffice.Infrastructure/Persistence/Conexao/TravaLimites.cs              # pg_advisory_xact_lock
src/Tarsys.Backoffice.Api/Controllers/Gestao/{StaffPlanosController,StaffParametrosController,StaffEmpresasController,StaffLicencasController}.cs
tests/... UnitTests/Domain/Gestao/{PlanoTests,LicencaPlanoTests,ModuloEmpresaTests,ResolucaoTests,ParametroDefinicaoEdicaoTests}.cs
          IntegrationTests/Planos/ (cenário, planos, licenças, limites, concorrência, exceções, parâmetros, eventos, migração, pronto quando)
          IntegrationTests/Contratos/ContratoPlanosTests.cs
docs/front/16, 17 (novos) · 00 · 09 · 10 · 11 · 12 · 13 · README
docs/contratos/configuracao.v1.schema.json · eventos/TenantProvisionado.v2.schema.json · erros.md · README
docs/produto/visao-e-arquitetura.md (§8.3: módulos só leitura, Q7) · docs/processo/homologacao-render.md (migração com dados)
```

**Structure Decision**: a da 001–006 (`docs/padroes/README.md`). Pastas de feature novas `Gestao/Features/Planos/` e `Gestao/Features/Modulos/`; pasta de testes `IntegrationTests/Planos/`.

## Complexity Tracking

| Ponto | Por que é necessário | Alternativa mais simples recusada porque |
|---|---|---|
| Expand/contract na licença (`PlanoId` nulo + coluna texto mantida) | Art. VIII: só aditivo; o `Down` e um deploy com a versão anterior continuam funcionando | Trocar a coluna texto por FK obrigatória num deploy só quebra a regra das migrações |
| SQL de dados na migração | Q1: as licenças existentes precisam de plano sem mudar o que o produto recebe | Deixar sem plano exigiria regra "sem plano" em toda leitura (Q1 B, recusada) |
| Trava `pg_advisory_xact_lock` | FR-022: a última vaga não pode ser dada duas vezes | Índice único não expressa "até N acessos"; `serializable` em todo command derrubaria outras transações |
| Destinatários do evento por tipo de mudança (R10) | FR-026: só quem foi afetado recebe | Avisar todas as empresas do produto a cada mudança geraria releituras inúteis em todos os produtos |

## Riscos

- **Regressão na configuração da 004** ao trocar "todos os módulos" por "módulos efetivos": mitigado pelos planos legados com todos os módulos (R4), pelo teste de migração (SC-004) e pelos testes de configuração da 004, que passam a criar o plano pelo helper.
- **Testes antigos com plano em texto livre**: vários testes da 002/004/005/006 criam licença. O helper do cenário cria (ou reaproveita) um plano com todos os módulos e sem limites; se algum teste montar a licença por SQL, ajusta-se só o preparo.
- **Função de código derivado no SQL** (acentos, colisões): coberta pelo teste de migração com textos acentuados, repetidos em caixa diferente e começando por dígito.
- **Volume de eventos ao alterar um plano grande**: uma transação com muitas linhas na outbox; aceitável no piloto. Se crescer, o R10 permite trocar por um evento por produto em lote (mudança de contrato, fora da 007).
- **Trava e conexão**: a trava depende de a Identidade e a Gestao usarem a mesma conexão e transação do command (001, `UnidadeDeTrabalho`); o teste de concorrência prova.
- **Produtos tratando `modulos` como informativo**: CRM e Bot precisam passar a desligar funcionalidade pelo módulo; enquanto não fazem, o plano não restringe nada lá. Entra no aviso.

## O que depende do CRM e do Bot (fora deste repositório)

- Tratar `modulos` da configuração como lista real (módulo ausente = funcionalidade desligada).
- Medir e aplicar `MaxInstancias` (Bot: números conectados) e `MaxMensagensMes` (Bot: envios no mês) quando vierem em `limites`.
- Combinar com o staff as chaves, tipos, padrões e faixas dos parâmetros `crm.*` e `bot.*` que cada produto lê, para o staff cadastrar (o Backoffice não tem seed deles).
- Mostrar `licenca.plano` como código (não mais o texto livre).
- O usuário local de suporte continua fora do `MaxUsuarios` no produto (já pedido na 006).
- Nada disso bloqueia a 007: os testes daqui usam o `bot-api`/`crm-api` do servidor de teste e o receptor falso.

## Próximos passos

1. `/speckit-tasks` → `/speckit-analyze` → G2.
2. Depois da 007 em produção: feature pequena de contract (tirar `Licenca.Plano` texto, `PlanoId` obrigatório).
3. Na homologação, depois do deploy: conferir os planos legados criados (quickstart, manual).
