# Research: Fundação do Backoffice (001)

Decisões técnicas do plano. Cada uma: **Decisão**, **Motivo**, **Alternativas**. Marcação: **[Lucas]** decidido pelo Lucas; **[Proposta]** decisão do Claude, aceita até ser contestada; **[Builder]** fica para quem implementa. Padrões do CRM por link (ADR-0012): [estrutura de pastas](<../../../../Tarsys CRM/crm-server/docs/padroes/estrutura-de-pastas.md>), [CQRS e controllers](<../../../../Tarsys CRM/crm-server/docs/padroes/cqrs-e-controllers.md>), [testes](<../../../../Tarsys CRM/crm-server/docs/padroes/testes.md>), [migrações](<../../../../Tarsys CRM/crm-server/docs/padroes/migracoes.md>).

## R1. Versão do .NET

- **Decisão:** .NET 10 (LTS), como no CRM. **[Lucas, stack da constituição]**
- **Motivo:** LTS vigente; mesma versão dos três projetos.
- **Instalado:** SDK 10.0.404 (runtime 10.0.15) em 2026-11-26, ao lado do 8.0.121 e do 9.0.306. O `global.json` fixa o 10.0.404 com `rollForward: latestPatch` (T001).
- **Alternativas:** .NET 9 (STS, suporte termina antes); .NET 8 (LTS mais antigo, sem as melhorias de OpenAPI nativo).

## R2. Estrutura da solução

- **Decisão:** a do CRM, com uma camada a mais de pasta por módulo. **[Proposta]**

```
Tarsys.Backoffice.sln
Directory.Build.props  .editorconfig  docker-compose.yml  .github/workflows/ci.yml
src/
  Tarsys.Backoffice.Api/            Controllers/<Modulo>/, Middlewares/, Http/ (ResultToHttp), Program.cs
  Tarsys.Backoffice.Application/    Abstractions/, Behaviors/, Dispatching/, <Modulo>/Features/<Recurso>/<CasoDeUso>/
  Tarsys.Backoffice.Domain/         Abstractions/ (Entity, Result, Error), <Modulo>/<Agregado>/
  Tarsys.Backoffice.Infrastructure/ Persistence/{Identidade,Gestao,Comum}/, Outbox/, Email/, Parametros/, Observabilidade/
tests/
  Tarsys.Backoffice.UnitTests/  Tarsys.Backoffice.IntegrationTests/  Tarsys.Backoffice.ArchitectureTests/
```

  Módulos: `Identidade`, `Gestao`, `Comum`. As regras de dependência entre projetos são as do CRM.
- **Motivo:** mesmo modelo mental dos três projetos; a pasta por módulo deixa a fronteira do Art. III visível e testável.
- **Alternativas:** um `.csproj` por módulo (fronteira pelo compilador, mas 3× mais projetos para dois sócios; pode vir por ADR se um módulo for extraído).

## R3. Um contexto de banco por módulo, na mesma transação

- **Decisão:** `IdentidadeDbContext` (schema `identidade`), `GestaoDbContext` (schema `gestao`) e `ComumDbContext` (schema `comum`, dono das tabelas `Auditoria` e `OutboxMensagem`). **[Proposta]**
  - Os contextos de módulo **também mapeiam** `comum.Auditoria` e `comum.OutboxMensagem`, com `ExcludeFromMigrations()`: assim auditoria e outbox entram no **mesmo `SaveChanges`** e na mesma transação do caso de uso, sem coordenar dois contextos. Só o `ComumDbContext` gera migração dessas tabelas.
  - Os três usam a **mesma conexão por request** (`NpgsqlDataSource` + conexão scoped). O decorator `Transacao` abre a transação na conexão e todos os contextos usados no request entram nela (`Database.UseTransaction`).
  - Cada contexto tem sua tabela de histórico de migração no próprio schema (`__EFMigrationsHistory` em `identidade`, `gestao`, `comum`).
- **Motivo:** cumpre o Art. III (sem FK entre schemas, cada módulo só vê suas tabelas) e o FR-010 (outbox na mesma transação) sem transação distribuída.
- **Alternativas:** um contexto só com schemas (como no CRM): mais simples, mas qualquer handler enxergaria as tabelas do outro módulo; o teste de arquitetura teria que vigiar `DbSet` por `DbSet`. Transação distribuída entre contextos: desnecessária num banco só.

## R4. Dispatcher e pipeline

- **Decisão:** dispatcher próprio do CRM (ADR-0012 → ADR-0005 do CRM, ainda Proposta lá), copiado, com os decorators `Log → Validacao → Transacao → Handler`. O decorator `Modulo` do CRM **não** entra: o Backoffice não tem módulo licenciável por empresa. **[Proposta]**
- **Motivo:** mesmo modelo dos três projetos; sem dependência de licença (MediatR é comercial desde a v13).
- **Alternativas:** MediatR (pacote a mais e licença); decorator `Modulo` (sem uso aqui).

## R5. Auditoria por interceptor

- **Decisão:** `SaveChangesInterceptor` registrado nos contextos de módulo. Para cada entidade `Added/Modified/Deleted` grava uma linha em `comum.Auditoria` no mesmo `SaveChanges` (R3). "Quem" vem de `IUsuarioAtual`; sem token, `sistema` (FR-009). Campos sensíveis são marcados na configuração Fluent (`.Sensivel()`, uma anotação do EF) e ficam fora do antes/depois. Commands sem alteração não gravam nada. **[Proposta]**
- **Motivo:** o handler não precisa lembrar (Art. XI); a marcação na configuração mantém o Domain sem atributos (padrão global: Fluent API).
- **Alternativas:** auditoria no decorator `Transacao` (não vê o antes/depois das entidades); trigger no Postgres (não sabe quem é o usuário nem o `CorrelationId`).

## R6. Outbox: gravação, worker e trava entre instâncias

- **Decisão:** **[Lucas: trava + teste com dois workers; Proposta: mecanismo]**
  - `OutboxMensagem` com `Tipo` (`Webhook` ou `Email`), `Status` (`Pendente | Entregue | Falhou`), `Tentativas`, `ProximaTentativaEm`, `BloqueadoAte`, `BloqueadoPor`.
  - O worker (`BackgroundService`, a cada 5 s **[Builder]**) **reserva** um lote numa transação curta: `UPDATE ... SET BloqueadoAte = now() + 1 min, BloqueadoPor = <instância> WHERE Id IN (SELECT Id ... WHERE Status = 'Pendente' AND ProximaTentativaEm <= now() AND (BloqueadoAte IS NULL OR BloqueadoAte < now()) ORDER BY CriadoEm LIMIT 20 FOR UPDATE SKIP LOCKED) RETURNING ...`. Entrega **fora** da transação e depois grava o resultado. Se a instância morrer no meio, a reserva vence em 1 min e outra instância pega (entrega "pelo menos uma vez"; o receptor é idempotente).
  - Retentativa: 1ª tentativa + 5 retentativas (1 min, 5 min, 15 min, 1 h, 6 h); a 6ª falha vira `Falhou` (interpretação do "depois da 5ª falha" do CRM, contando as retentativas — confirmar com o CRM). Timeout de 10 s e regra de `Falhou` em 4xx: as do [transporte do CRM](<../../../../Tarsys CRM/crm-server/docs/contratos/webhooks.md>) (FR-011).
- **Motivo:** `FOR UPDATE SKIP LOCKED` é o jeito padrão no Postgres de dividir fila entre consumidores sem duplicar; a reserva com prazo evita segurar transação durante a chamada HTTP de até 10 s.
- **Alternativas:** `pg_advisory_lock` global (só uma instância trabalha; simples, mas sem paralelismo e com risco de lock órfão); broker (RabbitMQ) — infraestrutura nova, fora do escopo (ADR-0006 do CRM).

## R7. Assinatura dos webhooks

- **Decisão:** HMAC-SHA256 sobre `timestamp + "." + corpoBruto`, headers `X-Tarsys-Event-Id`, `X-Tarsys-Event-Type`, `X-Tarsys-Timestamp`, `X-Tarsys-Signature`, `X-Correlation-Id`, exatamente como no transporte do CRM. Segredo por destino vindo de configuração/secret de ambiente (FR-013); aceita dois segredos durante rotação. `HttpClient` tipado via `IHttpClientFactory`. **[Definido no CRM]**
- **Teste:** o receptor de teste valida a assinatura com o mesmo algoritmo, em tempo constante.

## R8. E-mail: SMTP, dois modos e conteúdo protegido

- **Decisão:** **[Lucas: modos; Proposta: implementação]**
  - Uma implementação SMTP de `IEnvioEmail` com **MailKit** (o `System.Net.Mail.SmtpClient` é marcado pela Microsoft como não recomendado para código novo). Gmail e Brevo mudam só host, porta, usuário e senha (FR-015).
  - **Imediato** (código do 2FA): `IEnvioEmail.EnviarAsync` direto; falha volta como `Result` de erro.
  - **Pela fila** (convite, redefinição, avisos): `IFilaEmail.Enfileirar` grava `OutboxMensagem` `Tipo = Email` na transação; o mesmo worker entrega pelo `IEnvioEmail`.
  - O conteúdo do e-mail na fila é **cifrado** com ASP.NET Core Data Protection (propósito `Tarsys.Backoffice.Email.v1`) antes de gravar e decifrado só no envio (FR-016a). As chaves do Data Protection ficam em volume persistido (visão §11), nunca na imagem.
- **Alternativas:** `SmtpClient` nativo (obsoleto para código novo); SDK do Brevo (pacote a mais, prende ao provedor); cifra própria com AES (reinventa gestão de chave que o Data Protection já faz).

## R9. Parâmetros

- **Decisão:** **[Proposta]**
  - `ParametroDefinicao` e `ParametroValor` no schema `gestao`. Valor guardado em `jsonb` e convertido para o tipo da definição.
  - As 12 definições `auth.*` entram por **`HasData` na migração**, com ids fixos: idempotente por natureza, versionado no git e revisado no PR. Mudar um padrão depois = migração nova (mudança de comportamento, revisada como tal).
  - Leitura por `IParametros.ObterAsync<T>(chave, empresaId?)` na Application, resolvendo Empresa → Sistema. Sem cache na 001. Chave inexistente lança exceção (erro de programação, edge case da spec).
  - Gravação por caso de uso `DefinirValorParametro` (sem endpoint, FR-020), com validação de faixa → `PARAMETRO_FORA_DA_FAIXA`.
- **Alternativas:** seed por código na inicialização (mais flexível, mas roda a cada start e esconde a mudança do PR); cache de 5 min (otimização prematura antes de haver leitura a cada login).

## R10. Correlação, logs, traces e métricas

- **Decisão:** **[Proposta]**
  - Middleware lê `X-Correlation-Id` (até 64 caracteres `[A-Za-z0-9-_.]`; fora disso gera um novo) e devolve no response; entra no escopo do log, na auditoria e no header do webhook.
  - Serilog com saída JSON no console (o Docker coleta). Enricher com `EmpresaId`, `AcessoId`, `CorrelationId`. Filtro de destruturação que nunca loga corpo de request, senha, código, token, segredo ou corpo de e-mail.
  - OpenTelemetry: traces de ASP.NET Core, HttpClient e Npgsql; métricas com um `Meter` `Tarsys.Backoffice` e o instrumento `backoffice.outbox.falhou` (quantidade de eventos `Falhou`, FR-011a). Exportação OTLP **só se** `OTEL_EXPORTER_OTLP_ENDPOINT` estiver configurado; sem coletor, nada é exportado e a falha também sai no log de erro.
- **Alternativas:** endpoint Prometheus (o exporter oficial ainda é pré-release); Seq/Elastic (serviço a mais na VPS).

## R11. Health checks

- **Decisão:** `/health` sem dependências; `/health/ready` com a verificação do `DbContext` (pacote da Microsoft para EF Core). Fora de `/api/v1`, sem autenticação, sem detalhes no corpo em produção. **[Proposta]**
- **Alternativas:** `AspNetCore.HealthChecks.NpgSql` (terceiro, sem necessidade).

## R12. OpenAPI

- **Decisão:** geração nativa do ASP.NET Core (`Microsoft.AspNetCore.OpenApi`), servida em `/openapi/v1.json` só fora de produção (FR-027). Interface visual: nenhuma por padrão. **[Proposta]**
- **Alternativas:** Swashbuckle (deixou de vir no template a partir do .NET 9); Scalar como interface visual (pacote a mais; pode entrar se o Lucas quiser).

## R13. Limpeza da outbox

- **Decisão:** `BackgroundService` diário apaga `Entregue` com `ProcessadoEm` mais antigo que `Outbox:RetencaoEntreguesDias` (padrão 30, configuração de infraestrutura). `Falhou` nunca é apagado pela limpeza (FR-012a). Apaga em lotes de 1.000 para não travar a tabela. **[Lucas: regra; Proposta: mecanismo]**

## R14. Testes

- **Decisão:** **[Lucas, 26/11: pacotes aprovados e AwesomeAssertions]**
  - xUnit, NSubstitute, Testcontainers (PostgreSQL) e `WebApplicationFactory`, como no CRM.
  - **Asserções:** o FluentAssertions passou a ter **licença comercial paga a partir da versão 8** (2025). Opções: fixar na **7.x** (Apache 2.0, sem evolução), usar o **AwesomeAssertions** (fork comunitário da 7, mesma sintaxe, licença Apache 2.0) ou o **Shouldly**. **Escolhido: AwesomeAssertions [Lucas, 26/11].** Pendente: avisar o CRM e o Bot, que têm o FluentAssertions na stack.
  - Testes de arquitetura: **NetArchTest.Rules** (pendente de aprovação também no CRM).
  - E-mail nos testes de integração: container **Mailpit** pelo Testcontainers genérico (sem pacote novo); o teste lê a mensagem pela API HTTP do Mailpit.
  - Receptor de webhook de teste: um servidor HTTP mínimo dentro do próprio teste (sem pacote novo).
  - Nomes: `Metodo_Cenario_ResultadoEsperado`, em português, como no CRM.
- **Alternativas:** banco em memória do EF (proibido pelo padrão de testes do CRM); WireMock.Net para o receptor (pacote a mais sem ganho).

## R15. Ambiente de desenvolvimento e CI

- **Decisão:** **[Lucas: Compose; Proposta: detalhes]**
  - `docker-compose.yml` com `postgres:18` (banco `tarsys_backoffice`, porta 5433 no host para não colidir com o PostgreSQL 18 já instalado na máquina do Lucas) e `axllent/mailpit` (SMTP 1025, caixa de entrada em http://localhost:8025). Credenciais de desenvolvimento em `.env` ignorado pelo git, com `.env.example` versionado.
  - A API em desenvolvimento roda em `https://localhost:5001` (fecha a pendência do `docs/front/00-referencia-comum.md` §1).
  - CI no GitHub Actions (`ubuntu-latest`, que tem Docker para o Testcontainers): `dotnet restore`, `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, `dotnet test`. Roda em todo PR e push na `main`.
- **Alternativas:** Postgres instalado localmente (escolha B, recusada pelo Lucas); Azure DevOps (o código está no GitHub).

## R16. Tempo e testes de tempo

- **Decisão:** `TimeProvider` do .NET (nativo) em todo código que depende de hora (retentativa, reserva, limpeza), com `FakeTimeProvider` nos testes (pacote `Microsoft.Extensions.TimeProvider.Testing`, da Microsoft — pendente de aprovação). **[Proposta]**
- **Alternativas:** interface `IClock` própria (o .NET já tem `TimeProvider`).
