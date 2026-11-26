<!--
Sync Impact Report
- Versão: 1.1.0 → 1.1.1 (PATCH: stack de testes troca FluentAssertions por AwesomeAssertions, mesma
  sintaxe, licença Apache 2.0 [Lucas, 26/11]; avisar CRM e Bot).
- Versão anterior: 1.0.0 → 1.1.0 (MINOR: regra nova no Art. VII)
- Art. VII ganha "Fluxos para o front": todo fluxo usado por um front fica em docs/front/, com o nível de
  detalhe definido no artigo, e muda no mesmo PR que o código. [Lucas, 26/11]
- Art. XII: gates do CRM seguidos por link, sem cópia (ADR-0012). [Lucas, 26/11]
- Templates: plan-template.md (Constitution Check, Art. VII) ✅, spec-template.md (seção "Fluxos para o
  front") ✅, tasks-template.md (task de atualizar docs/front) ✅. Spec Kit instalado em 2026-11-26.
- Pendências: TODO(RATIFICACAO) até a aprovação dos sócios.
- Histórico: 1.0.0 (2026-11-26) — primeira versão, derivada das constituições do CRM (1.0.0) e do
  TarsysBot (1.0.0) e da visão do Backoffice.
-->

# Constituição do Backoffice Tarsys (server)

O Backoffice é o **serviço interno da Tarsys** e a fonte da verdade de duas coisas para todos os
produtos: **quem é quem** (login único: pessoas, acessos, credenciais, 2FA, sessões e tokens) e
**o que cada empresa contratou** (empresas, unidades, produtos, licenças, módulos, limites e
parâmetros). É **só backend**: as telas ficam em outro projeto. [Lucas]

Estas regras valem para **toda** feature, todo plano e todo PR deste repositório. Planos, ADRs e
revisores **citam o artigo** ("viola Art. II"), sem repetir o texto. Contexto e motivação estão em
[`docs/produto/visao-e-arquitetura.md`](../../docs/produto/visao-e-arquitetura.md).

Legenda usada nas specs: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude,
aceita até ser contestada. **[Builder]** = fica a critério de quem implementa.

## Princípios

### Art. I — Núcleo genérico, nada por cliente

O código não conhece segmento nem cliente. É proibido `if (empresa == …)`, ramificação por segmento
ou tabela, classe, endpoint ou cargo feitos para um cliente específico. O que é específico de um
cliente vira cadastro, plano, módulo ou parâmetro. O campo `Segmento` da empresa serve só para
relatório interno e nunca entra em regra.

- *Motivo:* o Backoffice atende todos os produtos e todos os clientes da Tarsys.
- *Verificação:* revisão humana; agente `guardiao-arquitetura` quando existir.

### Art. II — Isolamento entre empresas (inegociável)

- Toda entidade que pertence a uma empresa tem `EmpresaId`.
- A API usada por pessoas do cliente (área "Minha empresa") aplica filtro global por `EmpresaId`, que vem
  **só** da claim `tenant_id` do token, nunca de header, rota ou corpo.
- A API do staff é administrativa: exige cargo `StaffTarsys`, é marcada `[AdministrativeAccess]` e toda
  ação é auditada (Art. XI).
- Recurso de outra empresa responde **404**, nunca 403.
- Todo endpoint da área "Minha empresa" tem teste de isolamento (empresa A não lê, não lista, não altera e
  não desativa acessos ou dados da empresa B), inclusive para o Gerente fora das unidades dele.

- *Motivo:* um vazamento entre clientes, ainda mais no serviço de login, mata todos os produtos de uma vez.
- *Verificação:* testes de isolamento e de arquitetura.

### Art. III — Dois módulos com fronteira

- O Backoffice é um monólito modular com dois módulos de negócio [Lucas]:
  - **Identidade** (schema `identidade`): pessoas, acessos, credenciais, 2FA, sessões, tokens,
    clientes OIDC, modo suporte e registro de autenticação;
  - **Gestao** (schema `gestao`): empresas, unidades, produtos, módulos, planos, licenças, parâmetros e
    destinos de webhook.
- Transversal (schema `comum`): auditoria e outbox.
- Um módulo não lê nem escreve tabelas do outro e não cria chave estrangeira entre schemas. A comunicação
  é por contrato interno (ex.: `IGestaoConsulta`) ou evento interno.

- *Motivo:* o login pode virar serviço separado um dia sem reescrever a gestão, e vice-versa.
- *Verificação:* testes de arquitetura (referências entre projetos e entre `DbContext`s).

### Art. IV — Configuração sem efeito colateral e sem deploy

- Tempos de sessão, regras de bloqueio, validade de códigos e demais regras de segurança são
  **parâmetros** (`ParametroDefinicao`), nunca constantes no código nem `appsettings`. [Lucas]
- Todo parâmetro novo tem `ValorPadrao` que **preserva o comportamento atual**, e mínimo e máximo
  quando é número. Valor fora da faixa é recusado.
- Os parâmetros `auth.*` só são alterados pelo staff.
- `appsettings` guarda só configuração de infraestrutura (conexões, URLs, provedor de e-mail), nunca
  regra por empresa.

- *Verificação:* teste "empresa sem valor mantém o comportamento" em todo parâmetro novo.

### Art. V — Controllers finos + CQRS

- O controller recebe o request, despacha **um** Command ou Query pelo `IDispatcher` e mapeia o `Result`
  para HTTP/ProblemDetails. Nada além disso.
- Regra de negócio fica no Domain e nos handlers. Commands escrevem dentro de uma transação e gravam a
  outbox na mesma transação. Queries são somente leitura (`AsNoTracking`).
- Neste projeto **não** se usam Minimal APIs. [Lucas]
- Exceção registrada: os endpoints OIDC (`/connect/*`) seguem o modelo do OpenIddict (passthrough em
  controllers), mas a regra de negócio deles (quem pode entrar em qual produto, claims emitidas) fica
  em handlers testáveis.

- *Verificação:* testes de arquitetura; revisão humana.

### Art. VI — Test-first (inegociável)

- Toda mudança de comportamento começa com um teste que **falha pelo motivo certo**. Só então vem o
  código mínimo para passar, e depois a refatoração. A evidência do teste vermelho fica na task.
- Cada critério de aceite da spec tem pelo menos um teste.
- O fluxo de login completo (senha, 2FA, troca de senha, authorize, token, refresh, logout, revogação)
  tem testes de integração com Testcontainers + Postgres, do pedido ao token emitido.
- Toda regra de segurança (mensagem única, bloqueio, validade de código, uso único de link, recusa de
  cargo) tem teste próprio.

- *Verificação:* gate G3; revisão humana.

### Art. VII — Contratos versionados

- O Backoffice é dono de contratos que o CRM e o TarsysBot consomem: **claims do token**, **configuração
  da empresa** e **eventos** (`TenantProvisionado`, `ConfiguracaoTenantAlterada`, `AcessoRevogado`).
- Esses contratos ficam em `docs/contratos/` (JSON Schema para eventos e configuração, tabela de claims) e
  em OpenAPI por feature, e mudam **no mesmo PR** que o código.
- Mudança incompatível exige versão nova: `/api/v2`, `version` do evento ou claim nova sem remover a antiga.
- Todo evento e a resposta de configuração têm teste de contrato contra o JSON Schema.
- Toda mudança de contrato avisa os repositórios consumidores (CRM e Bot) no PR.
- **Fluxos para o front.** Back e front são projetos separados [Lucas, 26/11]. Todo fluxo que um front
  usa fica documentado em `docs/front/`, **no nível de detalhe de quem nunca leu o código do back**:
  método, URL completa e headers; schema completo de pedido e resposta (cada campo com tipo,
  obrigatoriedade, formato, validação e exemplo); cookies (nome e flags) e CORS; detalhes de OIDC
  quando houver (parâmetros, PKCE, armazenamento e renovação de tokens, logout); claims usadas pela tela;
  tempos de sessão com o nome do parâmetro; todo código de erro com HTTP, exemplo de ProblemDetails e o
  comportamento exato da tela; limites de tentativa e `Retry-After`; diagrama de sequência e lista de
  estados da tela. O que é comum fica em `docs/front/00-referencia-comum.md`.
- Toda feature que cria ou muda um fluxo usado por um front **atualiza o arquivo do fluxo no mesmo PR**
  que o código, e a spec tem a seção *Fluxos para o front*. Detalhe ainda não decidido fica marcado
  ([Proposta] ou [Spec NNN]), nunca omitido.

- *Verificação:* testes de contrato; item do checklist de PR; revisão humana.

### Art. VIII — Migrações só aditivas

- Só são permitidas tabelas novas, colunas nullable ou com default e índices.
- Remover ou renomear segue expand/contract, em dois deploys.
- Toda migração tem o SQL gerado revisado no PR. Migrações das tabelas do Identity e do OpenIddict
  seguem a mesma regra.

### Art. IX — Dependências sob aprovação

- Nenhum pacote NuGet novo sem aprovação explícita do Lucas, registrada no PR.
- Já aprovados: ASP.NET Core Identity e OpenIddict. [Lucas]
- Pacote com vulnerabilidade conhecida quebra o build (`NuGetAudit`).

### Art. X — Observabilidade

- Logs estruturados (Serilog), sempre com `EmpresaId`, `AcessoId` e `CorrelationId`. Traces com
  OpenTelemetry. O `CorrelationId` é propagado nos webhooks.
- Erros seguem ProblemDetails com `code` estável (catálogo em `docs/contratos/erros.md`, compartilhado
  com o CRM e o Bot).

### Art. XI — Segurança, auditoria e LGPD (inegociável)

- **Nunca em log, resposta de erro ou banco em texto claro:** senha, código de 2FA, token, link de uso
  único, segredo de cliente ou de webhook. Senhas só em hash do ASP.NET Identity; segredos só em secret
  de ambiente.
- **Login não revela nada:** empresa inexistente, usuário inexistente, senha errada, acesso desativado ou
  bloqueado respondem do mesmo jeito (`CREDENCIAIS_INVALIDAS`) e no mesmo tempo. "Esqueci a senha"
  responde sempre 202.
- **Todo evento de autenticação é registrado** (login com sucesso ou falha, código enviado, troca e
  redefinição de senha, revogação, entrada e saída de modo suporte).
- **Toda alteração de cadastro, acesso, licença ou parâmetro é auditada** (quem, quando, o quê, antes e
  depois), por interceptor, sem depender de cada handler lembrar.
- **Staff só atua num cliente com sessão de suporte**, com motivo obrigatório, prazo e a claim `act` no
  token. O cliente pode ver o que a Tarsys fez.
- **Desativar ou alterar um acesso revoga as sessões dele na hora** e emite `AcessoRevogado`.
- 2FA obrigatório para `StaffTarsys`, `Administrador` e `Gerente`. [Lucas]
- Dado pessoal mínimo: nome, usuário e e-mail (opcional para Colaborador).
- Todo endpoint exige autorização por **cargo**. Endpoint que lê ou altera acesso ligado a unidade exige
  que o Gerente tenha aquela unidade.

- *Verificação:* revisão humana com checklist de segurança em todo PR que toca o módulo Identidade.

### Art. XII — Quality gates obrigatórios

- Nenhum código chega à `main` sem build sem warnings, testes verdes, análise estática, contrato
  atualizado e **revisão humana rigorosa**. Os gates são os do CRM (G1–G7), seguidos **por link, sem
  cópia** (ADR-0012): `crm-server/docs/processo/quality-gates.md`. O que o Backoffice faz diferente fica
  em `docs/processo/README.md`. [Lucas, 26/11]
- Pular um gate exige justificativa escrita no PR e aprovação humana.

## Stack obrigatória

Segue o padrão do Tarsys CRM [Lucas]; a fonte é o spec do `crm-server`. Se ele mudar, esta seção acompanha.

- .NET (versão LTS vigente) e C#, ASP.NET Core com Controllers.
- ASP.NET Core Identity + OpenIddict para o login. [Lucas]
- Dispatcher CQRS: o mesmo do CRM (ADR-0005 do CRM). Pipeline log → módulo → validação → transação.
- Result Pattern e FluentValidation. EF Core + PostgreSQL (database `tarsys_backoffice`).
- Serilog + OpenTelemetry. xUnit + AwesomeAssertions + NSubstitute + Testcontainers. (AwesomeAssertions no
  lugar do FluentAssertions, que passou a ter licença paga a partir da v8 [Lucas, 26/11].)
- Versionamento de API por URL (`/api/v1`). Identificadores de domínio em português.
- Envio de e-mail por interface (`IEnvioEmail`); provedor por configuração.
- Hospedagem: VPS + Docker Compose; nada pago sem decisão do Lucas.
- Conventional Commits.

## Fluxo de desenvolvimento

- **Documentar tudo antes de codar.** [Lucas]
- Toda feature passa pelo Spec Kit: `/speckit-specify` → `/speckit-clarify` → `/speckit-plan` →
  `/speckit-tasks` → `/speckit-analyze` → `/speckit-implement`, uma pasta por feature em `specs/NNN-nome/`,
  branch com o mesmo nome.
- A spec e o plano são aprovados por humano antes de qualquer código.
- O código antigo (`BackOffice/Antigo`) é **referência, não base**. [Lucas] Reaproveitar algo dele só com
  decisão registrada no plan da feature.

## Governança

- Esta constituição prevalece sobre qualquer outro documento do repositório.
- **Emenda:** PR que altera este arquivo, acompanhado de ADR, aprovado pelos dois sócios.
- **Versionamento semântico:** MAJOR quando remove ou muda o sentido de um artigo, MINOR quando acrescenta
  um artigo, PATCH para redação.
- Todo `plan.md` tem a seção *Constitution Check* com os 12 artigos. Uma violação só é aceita se
  justificada na tabela *Complexity Tracking* e aprovada pelo Lucas.

**Version**: 1.1.1 | **Ratified**: TODO(RATIFICACAO): data da aprovação dos sócios | **Last Amended**: 2026-11-26
