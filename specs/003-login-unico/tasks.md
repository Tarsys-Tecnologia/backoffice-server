# Tasks: Login único

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: **OBRIGATÓRIOS** (constituição Art. VI). Toda task de código é precedida por uma task de teste que deve FALHAR antes da implementação. Registre a evidência do vermelho sob a task (`> Evidência red: <comando + saída resumida>`).

**Formato**: `- [ ] Txxx [P?] [USn?] descrição com caminho`. Caminhos: `src/Tarsys.Backoffice.{Api,Application,Domain,Infrastructure}/`, `tests/Tarsys.Backoffice.{UnitTests,IntegrationTests,ArchitectureTests}/`.

**Pré-condição**: G2 aprovado em 2026-12-02 (Lucas: "Tudo aprovado"), incluindo os pacotes `OpenIddict.AspNetCore` e `OpenIddict.EntityFrameworkCore` 7.10.0 (research R1), a mudança da ADR-0002 (R2) e o download da lista de senhas comuns (R6). Os 5 ajustes do analyze (FR-002, FR-021, FR-022, FR-028, margem do tempo, citações de campos) já estão nas tasks.

As histórias dependem de pessoas e acessos existirem. Os testes das histórias criam os acessos por um auxiliar de teste (`tests/Tarsys.Backoffice.IntegrationTests/Infra/Identidades.cs`) que usa os casos de uso da fase 2, para não depender da US4.

---

## Phase 1: Setup

- [X] T001 Adicionar `OpenIddict.AspNetCore` 7.10.0 em `src/Tarsys.Backoffice.Api/Tarsys.Backoffice.Api.csproj` e `OpenIddict.EntityFrameworkCore` 7.10.0 em `src/Tarsys.Backoffice.Infrastructure/Tarsys.Backoffice.Infrastructure.csproj`; build e `NuGetAudit` limpos — research R1
  > Instalados com `dotnet add package`; build sem aviso e `NuGetAudit` limpo (nenhuma vulnerabilidade conhecida).
- [X] T002 [P] Embutir a lista de senhas comuns aprovada (research R6) em `src/Tarsys.Backoffice.Api/Recursos/senhas-comuns.txt` com a origem e a licença em `src/Tarsys.Backoffice.Api/Recursos/LEIA-ME.md`
  > `10k-most-common.txt` do SecLists baixado em 2026-12-02 num diretório isolado, conferido (texto ASCII, 10.001 linhas, sem caractere de controle) e somado a 75 senhas óbvias em português; 10.076 linhas únicas em minúsculas. Licença MIT conferida com o original. Embutido como `EmbeddedResource`; o leitor entra na T018.
- [X] T003 [P] ADR-0014 "Hash de senha do Identity sem UserManager" em `docs/adr/0014-hash-do-identity-sem-usermanager.md` e nota na ADR-0002 apontando para ela; índice `docs/adr/README.md` — research R2
  > Feito. ADR-0002 com status apontando para a 0014; índice atualizado.
- [X] T004 [P] Erros novos em `src/Tarsys.Backoffice.Domain/Abstractions/Error.cs` (`CREDENCIAIS_INVALIDAS`, `CODIGO_INVALIDO`, `MUITAS_TENTATIVAS`, `LINK_INVALIDO`, `USUARIO_DUPLICADO`, `CARGO_NAO_PERMITIDO`) e o mapeamento de status em `src/Tarsys.Backoffice.Api/Http/Problemas.cs` (401, 401, 429, 410, 409, 403); catálogo `docs/contratos/erros.md` — spec FR-034
  > Teste `tests/Tarsys.Backoffice.IntegrationTests/Http/CatalogoErrosTests.cs`. Evidência red: `dotnet build` → CS0117 `Error.Codigos` sem `CredenciaisInvalidas`, `CodigoInvalido`, `CargoNaoPermitido`... Verde depois. Incluído `CARGO_NAO_PERMITIDO` (403), que o catálogo `erros.md` e a visão §9.3 usam para o último Administrador; contrato `staff-acessos-api` e T045 alinhados (antes diziam `REGRA_NEGOCIO`). `erros.md` já tinha os códigos.

---

## Phase 2: Foundational (bloqueia as histórias)

### Testes primeiro

- [X] T005 [P] Unitário: `Usuario` (valor) aceita `^[a-z0-9._-]{3,30}$` e normaliza para minúsculas (data-model.md `Acesso.Usuario`) em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/UsuarioTests.cs`
  > Evidência red (T005–T008 e os testes de sessão): `dotnet build` dos testes unitários → CS0234/CS0246 `Domain.Identidade`, `Cargo`, `Pessoa` inexistentes. Verde depois de T013–T014 (192 unitários).
- [X] T006 [P] Unitário: `PoliticaSenha` recusa abaixo do mínimo do parâmetro, igual ao usuário (sem caixa) e da lista de comuns; aceita sem símbolos (spec FR-005, research R6) em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/PoliticaSenhaTests.cs`
- [X] T007 [P] Unitário: `Pessoa` — erro de senha conta, bloqueia em N erros por M minutos, acerto zera, senha provisória vence, e-mail obrigatório por cargo (data-model.md `Pessoa.ErrosSeguidos`, `Pessoa.BloqueadaAte`, `Pessoa.SenhaProvisoriaAte`, `Pessoa.Email`, `Pessoa.DoisFatoresLigado`) em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/PessoaTests.cs`
- [X] T008 [P] Unitário: `Acesso` — transições da tabela do data-model (`Acesso.Situacao`), unidades obrigatórias para Gerente/Colaborador e `"*"` para Administrador/Staff (`AcessoUnidade`), `StaffTarsys` só com `BACKOFFICE` (`AcessoProduto`), mudança de cargo/unidades/produtos/desativação gera revogação em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/AcessoTests.cs`
  > Também em `SessoesTests.cs`: `SessaoLogin` (ocioso, máximo, etapas, `amr`), `CodigoVerificacao` (5 tentativas, validade, reenvio, hash com sal) e `TokenUsoUnico` (uso único, vencimento, invalidação) — adiantam os testes de domínio de T034, T039 e T055, para o domínio nascer todo com teste.
- [X] T009 [P] Integração: `IGestaoConsulta` acha empresa por código em qualquer caixa, devolve unidades ativas e licença não cancelada por produto em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/GestaoConsultaTests.cs` — research R11
  > Evidência red: `dotnet build` → CS0234 `Application.Contratos` inexistente. O contrato ficou em `Application/Contratos` (não em `Application/Gestao/Contratos`), porque o teste de fronteira proíbe o Identidade de depender de `Application.Gestao.*`.
- [X] T010 [P] Arquitetura: Identidade só usa da Gestao a `IGestaoConsulta`; `[AdministrativeAccess]` exigido também nos controllers do staff em `Controllers.Identidade` em `tests/Tarsys.Backoffice.ArchitectureTests/FronteiraModulosTests.cs` e `AcessoAdministrativoTests.cs`
  > Teste novo `ContratoEntreModulos_FicaForaDosModulos` e regra `[AdministrativeAccess]` para os controllers `Staff*` de `Controllers.Identidade` (ainda não existem; a regra vale a partir da T051).
- [X] T011 [P] Integração: chaves do Data Protection gravadas no banco; uma segunda instância da API (mesmo banco) lê o cookie emitido pela primeira em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/DataProtectionTests.cs` — research R12, SC-008
  > Evidência red: com o repositório no banco desligado → `Expected ... ChaveDataProtection ... greater than 0L, but found 0L`. Restaurado → verde.
- [X] T012 [P] Integração: descoberta e JWKS publicados com o emissor do ambiente; com dois certificados de assinatura configurados, os dois aparecem no JWKS e o primeiro assina em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/DescobertaTests.cs` — spec FR-015, FR-032
  > Evidência red: sem o servidor OIDC → `404 (Not Found)` na descoberta e no JWKS. Restaurado → verde. A parte "o primeiro certificado assina" é conferida no fluxo da T024, quando houver token emitido.

### Implementação

- [X] T013 Domínio: `Usuario`, `Cargo`, `SituacaoAcesso`, `PoliticaSenha`, `Pessoa`, `Acesso` (com `AcessoUnidade`, `AcessoProduto`) conforme data-model.md (`Pessoa.Id`, `Pessoa.Nome`, `Pessoa.Email`, `Pessoa.EmailConfirmado`, `Pessoa.HashSenha`, `Pessoa.SenhaProvisoriaAte`, `Pessoa.DoisFatoresLigado`, `Pessoa.ErrosSeguidos`, `Pessoa.BloqueadaAte`, `Pessoa.CriadaEm`; `Acesso.Id`, `Acesso.PessoaId`, `Acesso.EmpresaId`, `Acesso.Usuario`, `Acesso.Situacao`, `Acesso.Cargo`, `Acesso.CriadoEm`, `Acesso.AlteradoEm`) em `src/Tarsys.Backoffice.Domain/Identidade/{Pessoas,Acessos}/`
  > Também `Acesso.RevogacaoPendente` (não persistido) para o handler chamar a revogação, e `Pessoa.ExigeCodigo(cargo)`.
- [X] T014 Domínio: `SessaoLogin`, `CodigoVerificacao`, `TokenUsoUnico`, `RegistroAutenticacao` conforme data-model.md (`SessaoLogin.EtapaPendente`, `SessaoLogin.Amr`, `SessaoLogin.IniciadaEm`, `SessaoLogin.UltimaAtividadeEm`, `SessaoLogin.EncerradaEm`; `CodigoVerificacao.HashCodigo`, `CodigoVerificacao.ExpiraEm`, `CodigoVerificacao.Tentativas`, `CodigoVerificacao.EnviadoEm`; `TokenUsoUnico.Finalidade`, `TokenUsoUnico.HashToken`, `TokenUsoUnico.ExpiraEm`, `TokenUsoUnico.UsadoEm`, `TokenUsoUnico.InvalidadoEm`; `RegistroAutenticacao.Evento`, `RegistroAutenticacao.Motivo`) em `src/Tarsys.Backoffice.Domain/Identidade/Sessoes/`
- [X] T015 Portas em `src/Tarsys.Backoffice.Application/Identidade/Portas.cs`: repositórios (pessoa, acesso, sessão, tokens, registro), `IHashSenha`, `IGeradorSegredo` (código de 6 dígitos e token de 32 bytes), `IRevogacaoSessoes`, `ISenhasComuns`; `IGestaoConsulta` em `src/Tarsys.Backoffice.Application/Gestao/Contratos/IGestaoConsulta.cs` — research R2, R7, R11
  > `IGestaoConsulta` em `src/Tarsys.Backoffice.Application/Contratos/IGestaoConsulta.cs` (ver T009). `IRevogacaoSessoes` só declarada; a implementação é a T050.
- [X] T016 Persistência: configurações Fluent (`IX_Acesso_EmpresaId_Usuario` único → `USUARIO_DUPLICADO` na `TraducaoUnicidade`; `xmin` em `Pessoa` e `Acesso`; `HashSenha` sensível na auditoria; `HashToken` único), `UseOpenIddict<...,Guid>()` com tabelas `OidcAplicacao`, `OidcAutorizacao`, `OidcToken`, `OidcEscopo`, e migração `AdicionarIdentidade` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/` (data-model.md `Acesso.Usuario`, `TokenUsoUnico.HashToken`, `Pessoa.HashSenha`)
  > Migração `AdicionarIdentidade` revisada: só `CREATE TABLE`/`CREATE INDEX` (inclui as quatro tabelas `Oidc*`), FKs dentro de `identidade`. Sessão, código, token de uso único e registro de autenticação ficam **fora da auditoria** (anotação nova `SemAuditoria`), e as entidades do OpenIddict também (o interceptor ignora o namespace `OpenIddict`), para nenhum segredo cair em `comum.Auditoria`.
- [X] T017 `GestaoConsulta` (implementa `IGestaoConsulta` com projeção e `AsNoTracking`) em `src/Tarsys.Backoffice.Infrastructure/Persistence/Gestao/GestaoConsulta.cs` — research R11
- [X] T018 Adaptadores na API: `HashSenhaIdentity` (`PasswordHasher`, rehash), `GeradorSegredo` (RNG criptográfico), `SenhasComunsEmbutidas` em `src/Tarsys.Backoffice.Api/Seguranca/` — research R2, R6, R7
  > Teste `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/AdaptadoresSegurancaTests.cs`. Evidência red: CS0246 `HashSenhaIdentity`, `GeradorSegredo`, `SenhasComunsEmbutidas` inexistentes.
- [X] T019 Data Protection no banco: tabela `comum."ChaveDataProtection"` + migração `AdicionarChavesDataProtection` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Comum/`, `IXmlRepository` e proteção por certificado (Staging/Production) em `src/Tarsys.Backoffice.Api/Seguranca/DataProtectionNoBanco.cs` (data-model.md `ChaveDataProtection.Xml`) — research R12
  > Repositório com SQL direto (Npgsql), sem pacote. O diretório local de chaves (`DataProtection:DiretorioChaves`) deixou de existir em todos os ambientes. Staging e Production exigem `DataProtection:Certificado` na subida; os testes de Production ganharam `BackofficeFactory.ComoProducao` com certificados de teste.
- [X] T020 OpenIddict: servidor (endpoints, PKCE obrigatório, code + refresh + client credentials, `DisableAccessTokenEncryption`, passthrough de authorize/token/logout), certificados por configuração e chaves efêmeras em Development/Testes, validação local para a API, cadastro dos clientes por configuração (*upsert*) e limpeza diária em `src/Tarsys.Backoffice.Api/Seguranca/Oidc/` — research R3, spec FR-015, FR-016, FR-032
  > Parcial na fase 2: servidor (endpoints, PKCE só S256, code + refresh + client credentials, JWT sem criptografia, passthrough), certificados por configuração com chaves efêmeras em Development/Testes e exigência em Staging/Production. Ficam para quando houver teste que os use: cadastro dos clientes por configuração (T031/T074), validação local para a API (T052) e limpeza diária (T059).
  > Fechada na fase 11 (conferência): cadastro dos clientes por configuração na fase 3 (T031) e na 10 (T074), validação local para a API do staff na fase 6 (T052), limpeza diária (`LimpezaOidc`) junto com a T059.
- [X] T021 Auxiliar de teste `Identidades` (cria empresa, unidades, licenças e acessos com senha pelos casos de uso) e cliente OIDC de teste (PKCE, cookie, CSRF) em `tests/Tarsys.Backoffice.IntegrationTests/Infra/{Identidades,ClienteOidc}.cs`
  > Feito no início da fase 3. `Identidades` cria empresa e licenças pela API do staff e o acesso direto no banco (com senha pelo `IHashSenha`), porque os casos de uso de acessos são da fase 6. `ClienteOidc` usa HTTPS de teste, cookies, CSRF e PKCE, e valida o token só com o JWKS.

**Checkpoint**: T005–T012 verdes.

---

## Phase 3: User Story 1 — Colaborador entra no CRM pelo login único (P1) 🎯 MVP

**Goal**: authorize → entrar → token do CRM validado só pelo JWKS; SSO para o Bot; `access_denied` sem produto ou com licença cancelada.

### Testes ⚠️

- [X] T022 [P] [US1] Unitário: handler `Entrar` → `Concluido` para Colaborador sem 2FA; `CREDENCIAIS_INVALIDAS` para empresa/usuário inexistentes, senha errada, acesso `Pendente`/`Desativado`, empresa desativada; código da empresa em qualquer caixa em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/EntrarHandlerTests.cs` — spec FR-006, FR-007
  > Evidência red (T022, T023): `dotnet build` → CS0234 `Identidade.Features` e CS0246 `EntrarHandler`/`ObterDadosTokenHandler` inexistentes. A recusa é sucesso do caso de uso com `Recusado = true`, para a transação gravar o registro de autenticação (e, na fase 8, o contador de erros).
- [X] T023 [P] [US1] Unitário: handler `Autorizar` recusa produto não liberado, licença `Cancelada` e cargo não permitido no cliente; aceita licença `Suspensa`/vencida em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/AutorizarHandlerTests.cs` — spec FR-018
- [X] T024 [P] [US1] Integração ponta a ponta: authorize `crm-web` sem sessão → 302 para `Login:UrlFront`; `entrar`; authorize → código; token → JWT validado **só com o JWKS** (assinatura, `iss`, `aud = CRM`, `exp`) com as claims do contrato (`sub`, `pessoa_id`, `tenant_id`, `name`, `preferred_username`, `cargo`, `unidades`, `amr = ["pwd"]`) em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/LoginColaboradorTests.cs` — US1-1, SC-001
  > Evidência red (T024–T027): antes dos controllers → `Expected 302, but found 400` no authorize, `404` em `/sessao` e `/entrar` (10 de 11). Verde depois. Confere no JSON do token que `amr` e `unidades` são listas mesmo com um item, `aud = CRM` e validade de 10 min (`auth.tokenAcesso.minutos`). Incluído `prompt=none` → `login_required` (fluxo 01), com teste que falhou antes.
- [X] T025 [P] [US1] Integração: com a sessão do CRM, authorize `bot-web` emite código sem `entrar` (Bot liberado); sem o Bot ou com licença do Bot `Cancelada` → `error=access_denied` no `redirect_uri`; `redirect_uri` não cadastrado → recusa sem redirecionar; `/connect/token` chamado do navegador com `Origin` de cliente cadastrado recebe os headers CORS e outra origem não — US1-2, US1-3, FR-022
- [X] T026 [P] [US1] Integração: refresh rotativo — renovação devolve novo par; reuso do refresh antigo → `invalid_grant` e o novo também deixa de valer — US1-5, FR-020
  > O OpenIddict aceita reuso do refresh por 30 s por padrão; ficou `SetRefreshTokenReuseLeeway(0)` para o reuso revogar a família na hora (FR-020).
- [X] T027 [P] [US1] Integração: `GET /sessao` devolve `csrf`; `POST /entrar` sem `X-CSRF-TOKEN` → 400 `VALIDACAO` com `errors.csrf`; cookie `tarsys.sessao` `HttpOnly`, `Secure`, `SameSite=Lax` em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/CsrfECookiesTests.cs` — FR-010, FR-011
  > `GET /sessao` também devolve `usuario`, `codigoEmpresa` e `emailMascarado` (só na etapa `CodigoEmail`, com teste unitário da máscara); contrato `autenticacao-api` e fluxo 02 alinhados.

### Implementação

- [X] T028 [US1] Casos de uso `ObterSessao` e `Entrar` (sessão de login, etapa, `amr`, registro de autenticação, hash de senha fictícia quando o acesso não existe) em `src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/` (data-model.md `SessaoLogin.AcessoId`, `SessaoLogin.EtapaPendente`, `SessaoLogin.Amr`, `SessaoLogin.Ip`, `SessaoLogin.Navegador`, `RegistroAutenticacao.Evento`, `RegistroAutenticacao.Motivo`)
  > A etapa sai do caso de uso como texto (`"CodigoEmail"`, `"TrocarSenha"`), não como o enum do domínio: o teste de arquitetura proíbe controller de depender do domínio (pegou isso).
- [X] T029 [US1] Casos de uso OIDC `Autorizar` (regras de produto, licença e cargo por cliente; claims do contrato; `sessao_id` na autorização) e `RenovarToken` (acesso ativo, produto e licença; sem ocioso/máximo ainda, que entram na US5) em `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/` — research R3, R4
  > Um caso de uso só (`ObterDadosTokenQuery`) para o authorize e para cada troca de código e renovação: as regras (acesso ativo, empresa ativa, produto liberado, licença não cancelada, cargo do cliente) são conferidas de novo a cada token. `unidades` e `amr` vão como claim de array JSON.
- [X] T030 [US1] Cookie de sessão, antiforgery (`X-CSRF-TOKEN`) e `AutenticacaoController` (`sessao`, `entrar`) em `src/Tarsys.Backoffice.Api/Controllers/Identidade/AutenticacaoController.cs` e `src/Tarsys.Backoffice.Api/Seguranca/SessaoLoginCookie.cs` — contrato autenticacao-api
- [X] T031 [US1] `OidcController` em passthrough (authorize, token) chamando os casos de uso; redirecionamento para `Login:UrlFront?retorno=` só com retorno relativo a `/connect/authorize` em `src/Tarsys.Backoffice.Api/Controllers/Identidade/OidcController.cs` — contrato oidc.md
  > Os clientes OIDC (`crm-web`, `bot-web`, `backoffice-web`, `conta-web`) são cadastrados na subida a partir de `Oidc:Clientes:<id>` (parte da T020).
  > O cadastro dos clientes não derruba a API se o banco não responde na subida (o liveness não depende do banco, teste da 001): registra aviso e tenta de novo a cada 30 s.
- [X] T032 [US1] CORS do `/connect/token` e `/connect/revoke` pelas origens dos clientes cadastrados em `src/Tarsys.Backoffice.Api/Seguranca/Oidc/CorsDosClientes.cs` — spec FR-022
  > `PoliticaCors` escolhe a política pelo caminho: `/connect/token` e `/connect/revoke` pelas origens dos clientes; o resto pela `Cors:Origens` da 002.
- [X] T033 [US1] Fluxos `docs/front/01-entrar-num-produto-oidc.md` e `02-login-codigo-empresa-usuario-senha.md` fechados (pontos **[Spec 003]**) no nível do Art. VII
  > Fluxos 01 e 02 com os pontos `[Spec 003]` fechados (rota `/entrar?retorno=`, `prompt=none`, código de 5 min, empresa desativada, campos do `GET /sessao`, cookie).

**Checkpoint**: SC-001 verde.

---

## Phase 4: User Story 2 — Cargo privilegiado passa pelo código do e-mail (P1)

### Testes ⚠️

- [X] T034 [P] [US2] Unitário: `CodigoVerificacao` — validade do parâmetro, 5 tentativas, reenvio só após 60 s, hash nunca igual ao código em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/CodigoVerificacaoTests.cs` (data-model.md `CodigoVerificacao.Tentativas`, `CodigoVerificacao.EnviadoEm`)
  > Feito na fase 2, em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/SessoesTests.cs`. Na fase 4, `CodigoVerificacao.Invalidar` (código anterior deixa de valer no reenvio), coberto em `CodigoHandlerTests`.
- [X] T035 [P] [US2] Integração: Administrador → `entrar` dá `CodigoEmail` (com `emailMascarado`) e o authorize não emite código; código do Mailpit → `Concluido` → token com `amr = ["pwd","otp"]`; código errado 5× → `CODIGO_INVALIDO` e a sessão parcial acaba; reenvio antes de 60 s → 429 com `Retry-After`; Colaborador com 2FA ligado também passa pelo código em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/CodigoEmailTests.cs` — US2-1 a US2-4, SC-002
  > Em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/CodigoEmailTests.cs`, lendo o código do e-mail real no Mailpit (busca por destinatário). Evidência red: `codigo` e `codigo/reenviar` → 404, e `entrar` sem `emailMascarado` (4 de 5). Verde depois. Confere também que o código não vai no assunto.

### Implementação

- [X] T036 [US2] Casos de uso `ConfirmarCodigo` e `ReenviarCodigo`; `Entrar` passa a exigir o código pelo cargo/`Pessoa.DoisFatoresLigado` em `src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/` (data-model.md `CodigoVerificacao.SessaoLoginId`, `CodigoVerificacao.HashCodigo`, `CodigoVerificacao.ExpiraEm`, `CodigoVerificacao.UsadoEm`, `Pessoa.DoisFatoresLigado`)
  > Testes unitários `CodigoHandlerTests` e dois novos em `EntrarHandlerTests` (código criado e e-mail enviado na hora; falha de envio devolve `ENVIO_EMAIL_FALHOU`). Evidência red: CS0246 `ConfirmarCodigoHandler`/`ReenviarCodigoHandler`. A recusa do código é sucesso do caso de uso, para gravar a tentativa; a 5ª encerra a sessão parcial.
- [X] T037 [US2] Modelo de e-mail do código em `src/Tarsys.Backoffice.Infrastructure/Email/Modelos/` e endpoints `codigo`, `codigo/reenviar` no `AutenticacaoController`
  > Modelo em `src/Tarsys.Backoffice.Application/Identidade/ModelosEmail.cs` (texto e HTML; o código nunca no assunto). `entrar` devolve `emailMascarado` e `reenvioEmSegundos`.
- [X] T038 [US2] `docs/front/03-codigo-por-email-2fa.md` fechado
  > Feito.

---

## Phase 5: User Story 3 — Primeiro acesso: convite ou senha provisória (P1)

### Testes ⚠️

- [X] T039 [P] [US3] Unitário: `TokenUsoUnico` — uso único, vencimento, invalidação por reenvio em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/TokenUsoUnicoTests.cs` (data-model.md `TokenUsoUnico.UsadoEm`, `TokenUsoUnico.InvalidadoEm`)
  > Feito na fase 2, em `SessoesTests.cs` (uso único, vencimento, invalidação).
- [X] T040 [P] [US3] Integração: convite — `POST /convite` com o token no corpo devolve nome/usuário/empresa; `POST /ativar` com senha válida → acesso `Ativo`, e-mail confirmado, link inválido depois (410 `LINK_INVALIDO`); vencido → 410; senha fora da política → 400; nenhuma rota tem o token no caminho em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/ConviteTests.cs` — US3-1, US3-2, US3-5, FR-012
  > Em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/PrimeiroAcessoTests.cs`, lendo o link do convite no Mailpit. Inclui reenvio (o anterior → 410, o novo vale), vencido → 410 e teste de que nenhuma rota da API tem `{token}` no caminho. Os testes de integração foram escritos depois dos endpoints (o vermelho desta fase está nos unitários); prova de que pegam o erro: sem a revogação das outras sessões → `Expected renovacao ... BadRequest, but found OK`.
- [X] T041 [P] [US3] Integração: senha provisória — `entrar` dá `TrocarSenha` e nenhum token sai antes; `trocar-senha` conclui e revoga as outras sessões do acesso; provisória vencida → `CREDENCIAIS_INVALIDAS`; troca voluntária exige `senhaAtual` em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/SenhaProvisoriaTests.cs` — US3-3, US3-4, FR-009, FR-013
  > Inclui `regrasSenha` no `GET /sessao` (pedido do fluxo 05; o teste falhou antes com `KeyNotFoundException`) e a troca voluntária derrubando a sessão do outro navegador enquanto a de quem trocou continua.

### Implementação

- [X] T042 [US3] Casos de uso `ConsultarConvite`, `Ativar`, `TrocarSenha` e serviço de convite (gera token, guarda hash, manda e-mail, invalida anteriores) em `src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/` (data-model.md `TokenUsoUnico.AcessoId`, `TokenUsoUnico.Finalidade`, `TokenUsoUnico.HashToken`, `TokenUsoUnico.ExpiraEm`, `Pessoa.SenhaProvisoriaAte`, `Pessoa.EmailConfirmado`)
  > Casos de uso `EnviarConvite` (comando reaproveitado pela fase 6 para criar acesso e reenviar convite), `ConsultarConvite`, `Ativar` e `TrocarSenha` em `PrimeiroAcesso.cs`, com testes unitários em `PrimeiroAcessoHandlerTests.cs` (evidência red: CS0246 nos handlers e em `IEnderecosLogin`). Nova senha igual à provisória → `VALIDACAO` (regra do fluxo 05, teste falhou antes). `IRevogacaoSessoes` implementada aqui (adianta parte da T050): encerra as outras sessões de login e revoga autorizações e tokens OIDC do `sub`.
- [X] T043 [US3] Modelo de e-mail do convite e endpoints `convite`, `ativar`, `trocar-senha`
  > Convite pela fila de e-mail (não pelo envio imediato); links por `Login:UrlAtivar` e `Login:UrlRedefinirSenha`.
- [X] T044 [US3] `docs/front/04-primeiro-acesso-por-convite.md` (token no corpo, não na URL) e `05-senha-provisoria-e-troca-obrigatoria.md` fechados
  > Fluxos 04 e 05 fechados; contrato `autenticacao-api` alinhado (resposta do `convite` e `regrasSenha` na sessão).

---

## Phase 6: User Story 4 — Staff: acessos das empresas e login no Backoffice (P1)

### Testes ⚠️

- [X] T045 [P] [US4] Unitário: handlers `CriarAcesso`/`EditarAcesso`/`MudarSituacaoAcesso` — `USUARIO_DUPLICADO`, e-mail obrigatório por cargo, unidade de outra empresa e produto sem licença → `REGRA_NEGOCIO`, último Administrador ativo não desativa nem rebaixa (`CARGO_NAO_PERMITIDO`, catálogo `erros.md`), `StaffTarsys` só na `TARSYS` em `tests/Tarsys.Backoffice.UnitTests/Application/Identidade/AcessosHandlerTests.cs` — FR-030, FR-031a
  > Em `AcessosHandlerTests.cs`. Evidência red: CS0246 `CriarAcessoHandler`, `EditarAcessoHandler`, `MudarSituacaoAcessoHandler`, `IConvites` inexistentes.
- [X] T046 [P] [US4] Integração: staff entra pelo `backoffice-web` (código do e-mail) e chama a API do staff com o Bearer; token de outro cargo ou de `crm-web` → 403; sem token → 401; em Production a chave é recusada e o Bearer aceito; fora de Production a chave ainda funciona e gera log de aviso sem a chave em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/AcessoStaffTests.cs` — US4-1, US4-2, FR-029, SC-007
  > Evidência red: antes da API, CS0234 `Api.Comandos` (o projeto de testes não compilava). Prova de que o teste pega o erro: com a política ignorando o Bearer → `Expected 200, but found 401` e `Expected 403, but found 401`. Restaurado → verde. Inclui o login do staff em Production (com certificados de teste) e o aviso no log sem a chave.
- [X] T047 [P] [US4] Integração: definir administrador (POST com cargo `Administrador`) → `Pendente`, todas as unidades, produtos de licença não cancelada, convite no Mailpit; criar colaborador sem e-mail + senha provisória (mostrada uma vez) → ele entra e troca a senha; desativar → sessões caem e `entrar` dá `CREDENCIAIS_INVALIDAS`; reativar volta; `versao` velha → 409; duas pessoas com o **mesmo e-mail** na mesma empresa recebem convites independentes e cada uma ativa o próprio acesso (FR-002); auditoria sem senha em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/StaffAcessosTests.cs` — US4-3 a US4-6
  > Em `StaffAcessosTests.cs`: definir administrador (Pendente, todas as unidades, produtos licenciados, convite, auditoria sem hash de senha), colaborador com senha provisória (`Cache-Control: no-store`) que entra e troca, desativar derruba a renovação e o login, reativar volta, versão velha → 409, `USUARIO_DUPLICADO`, lista com busca, último Administrador → 403 `CARGO_NAO_PERMITIDO`, mesmo e-mail em duas pessoas com convites independentes (FR-002).
- [X] T048 [P] [US4] Integração: comando `criar-staff` cria o `StaffTarsys` `Pendente` e manda o convite; com staff ativo, recusa em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/CriarStaffComandoTests.cs` — FR-031
  > Em `ComandosTests.cs`, num banco próprio criado no container (os outros testes criam staff no banco compartilhado). Também `gerar-certificado` (PFX com chave privada e senha) e argumentos faltando.

### Implementação

- [X] T049 [US4] Casos de uso `CriarAcesso`, `EditarAcesso`, `MudarSituacaoAcesso`, `GerarSenhaProvisoria`, `ReenviarConvite`, `ListarAcessos`, `ObterAcesso`, `CriarStaff` em `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/` (data-model.md `Acesso.Situacao`, `Acesso.Cargo`, `AcessoUnidade`, `AcessoProduto`, `Pessoa.Email`)
  > Em `src/Tarsys.Backoffice.Application/Identidade/Features/Acessos/`. `IConvites` (convite reaproveitado por criar acesso, reenviar e criar-staff). Último Administrador protegido com trava de transação do Postgres por empresa (`pg_advisory_xact_lock`) e contagem dos administradores ativos. Leitura por `IConsultasAcessos` com projeção.
- [X] T050 [US4] `IRevogacaoSessoes`: encerra as `SessaoLogin` do acesso e revoga as autorizações do OpenIddict pelo `sub` em `src/Tarsys.Backoffice.Infrastructure/Persistence/Identidade/RevogacaoSessoes.cs` — spec FR-024
  > Implementada na fase 5 (troca de senha) e usada aqui em editar, desativar e gerar senha provisória.
- [X] T051 [US4] `StaffAcessosController` (`/api/v1/empresas/{empresaId}/acessos...`) com `[AdministrativeAccess]` em `src/Tarsys.Backoffice.Api/Controllers/Identidade/StaffAcessosController.cs` — contrato staff-acessos-api
  > Rotas do contrato `staff-acessos-api`; `[AdministrativeAccess]` (a regra de arquitetura da T010 passa a valer para ele).
- [X] T052 [US4] Política `Staff` com Bearer (cliente `backoffice-web`, `aud = BACKOFFICE`, `cargo = StaffTarsys`) ou `ChaveStaff` fora de Production com log de aviso; `UsuarioDoRequest` lê o token em `src/Tarsys.Backoffice.Api/Seguranca/` — research R10
  > Esquema composto `Staff`: com `Authorization: Bearer` usa a validação local do OpenIddict; sem ele, a chave. A política exige `cargo = StaffTarsys` e, no token, `aud = BACKOFFICE` e `client_id = backoffice-web`. Cada uso da chave gera aviso no log (sem a chave). Completa a parte da T020 que tinha ficado para cá (validação local).
- [X] T053 [US4] Comandos `criar-staff` e `gerar-certificado` no executável da API em `src/Tarsys.Backoffice.Api/Comandos/` e desvio no `Program.cs` antes de subir o servidor — research R9
  > `Comandos.ExecutarAsync` em `src/Tarsys.Backoffice.Api/Comandos/Comandos.cs`; o `Program.cs` desvia antes de mapear as rotas e sai com o código do comando.
- [X] T054 [US4] `docs/front/13-staff-acessos.md` (novo), `10-staff-empresas.md` (login e definir administrador) e `00-referencia-comum.md` §2.1 (Bearer do staff)
  > Fluxo 13 novo; 10 e 00 §2.1 com o Bearer do staff; índice atualizado.

---

## Phase 7: User Story 5 — Sessão: ocioso, máximo por cargo e sair de tudo (P1)

### Testes ⚠️

- [X] T055 [P] [US5] Unitário: `SessaoLogin` — expira por ocioso e por máximo conforme o cargo (colaborador × privilegiada) com `FakeTimeProvider` em `tests/Tarsys.Backoffice.UnitTests/Domain/Identidade/SessaoLoginTests.cs` (data-model.md `SessaoLogin.IniciadaEm`, `SessaoLogin.UltimaAtividadeEm`)
  > Domínio coberto na fase 2 (`SessoesTests.cs`). Por cargo, em `EmitirTokenHandlerTests.cs` (antigo `ObterDadosTokenHandlerTests`): colaborador 120 min, privilegiada 30 min, máximo de 12 h com renovações seguidas, validade do refresh. Evidência red: CS0246 `EmitirTokenHandler`.
- [X] T056 [P] [US5] Integração: ocioso esgotado → `invalid_grant`; máximo esgotado com renovações contínuas → `invalid_grant`; sobrescrita do parâmetro por empresa vale no login seguinte em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/SessaoTests.cs` — US5-1, US5-2, US5-5, SC-004
  > Em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/SessaoTests.cs`, com `RelogioDeTeste` (um `TimeProvider` próprio, sem pacote). Evidência red: as 4 renovações que deviam ser recusadas passavam (`Expected 400, but found 200`). Verde depois.
- [X] T057 [P] [US5] Integração: logout pelo CRM → renovação do Bot da mesma sessão recusada e `GET /sessao` sem sessão; troca e redefinição de senha derrubam as outras sessões do acesso; `/connect/revoke` do refresh token impede a renovação — US5-3, US5-4, SC-005, FR-021
  > Em `SairTests.cs`. Evidência red: `/connect/logout` e `POST /sair` → 404. O revoke já passava (endpoint nativo do OpenIddict). A troca e a redefinição de senha derrubando as outras sessões estão nos testes da fase 5 e da fase 9.

### Implementação

- [X] T058 [US5] Ocioso e máximo no `RenovarToken` e no authorize com sessão existente; validade do refresh e do access token por principal pelos parâmetros `auth.*` (empresa → sistema) em `src/Tarsys.Backoffice.Application/Identidade/Features/Oidc/` — research R5, spec FR-023
  > `ObterDadosTokenQuery` virou `EmitirTokenCommand` (comando: grava a última atividade). Confere ocioso e máximo do cargo (`ParametrosAuth.TemposAsync`, empresa → sistema), conta cada token como atividade e define a validade do refresh = ocioso, sem passar do fim do turno. O `GET /sessao` segue os mesmos tempos.
- [X] T059 [US5] `EncerrarSessao` (logout passthrough e `POST /sair`): encerra a `SessaoLogin` e revoga as autorizações com o mesmo `sessao_id`; endpoint `revoke` — spec FR-021
  > Encerrar a sessão de login basta: cada troca e renovação confere a sessão, então nenhum produto aberto nela renova mais (não precisa guardar o `sessao_id` nas autorizações do OpenIddict). Logout sem `post_logout_redirect_uri` volta para o front de login. Limpeza diária (`LimpezaOidc`, parte adiada da T020) com teste em `LimpezaOidcTests`: tira os tokens usados e revogados, mantém o refresh válido (red: CS0234 antes da classe).
- [X] T060 [US5] `docs/front/07-renovacao-do-token-e-sessao.md` e `08-sair.md` fechados; `docs/contratos/token.md` com a regra de renovar só com atividade e o `amr`
  > Fluxos 07 e 08 fechados; `docs/contratos/token.md` com a regra de renovação definida.

---

## Phase 8: User Story 7 — Tela de login protegida (P1)

### Testes ⚠️

- [X] T061 [P] [US7] Integração: 5 erros seguidos → bloqueio por 15 min (parâmetros) com `CREDENCIAIS_INVALIDAS` mesmo com a senha certa; aviso por e-mail; redefinir desbloqueia em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/BloqueioTests.cs` — US7-1, FR-025
  > Em `BloqueioTests.cs`, com `RelogioDeTeste`: 5 erros → a senha certa recebe `CREDENCIAIS_INVALIDAS`, aviso no Mailpit, registro `Bloqueio` e motivo `Bloqueada`; aos 14 min ainda bloqueada, aos 16 min entra; um acerto no meio zera o contador. Unitários em `EntrarHandlerTests.cs` (bloqueio, senha certa conferida mesmo bloqueada, acerto zera). Evidência red: a senha certa entrava depois de 5 erros (`found <null>`); nos unitários, com o bloqueio desligado, 2 falhas. "Redefinir desbloqueia" passa para a T070 (a redefinição é da fase 9).
- [X] T062 [P] [US7] Integração: tempo de resposta de empresa inexistente, usuário inexistente, senha errada e acesso desativado sem diferença distinguível: 30 chamadas por caso (depois de aquecer), diferença entre as medianas menor que 50 ms e menor que 20% da maior mediana em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/TempoRespostaTests.cs` — SC-003
  > Em `TempoRespostaTests.cs`. Já passava antes da fase (o hash fictício para acesso inexistente é da fase 3); continua passando com o bloqueio, porque a senha é conferida antes de olhar o bloqueio.
- [X] T063 [P] [US7] Integração: acima do limite por IP em `entrar` e em `/connect/token` → 429 `MUITAS_TENTATIVAS` com `Retry-After`; IP do `X-Forwarded-For` só vale vindo de proxy confiável; `Host` fora de `AllowedHosts` → 400 em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/LimiteTentativasTests.cs` — US7-2, FR-026, FR-028
  > Em `LimiteTentativasTests.cs`, com o `IpDaConexaoDeTeste` (o TestServer não tem IP de conexão) e limites baixos só nesse host. Também: sem `Proxy:RedesConfiaveis`, o `X-Forwarded-For` é ignorado, e Production não sobe com `AllowedHosts = *`. Evidência red: a 4ª chamada voltava 401/400 em vez de 429, e Production subia com `*`. O 400 de `Host` fora do `AllowedHosts` já passava (middleware padrão do ASP.NET Core).
- [X] T064 [P] [US7] Integração: registro de autenticação de cada evento (login sucesso/falha com motivo, código, troca, redefinição, convite, saída, revogação) com IP, navegador e correlação; e nenhuma senha, código, token ou hash em log, auditoria ou registro em todo o fluxo em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/NadaSensivelTests.cs` — US7-3, FR-027, SC-006
  > Em `NadaSensivelTests.cs`: convite → ativar → senha errada → login com código (um errado antes) → troca de senha → sair → desativar pelo staff. Confere cada evento com IP, navegador e correlação, e procura senhas, código, link, access e refresh token e os dois hashes em logs, `comum."Auditoria"` e `identidade."RegistroAutenticacao"`. Evidência red: faltava `SessaoRevogada` (e o código, a troca e o convite saíam sem IP e navegador). A redefinição entra na T070.
- [X] T065 [P] [US7] Integração: em Staging, `/api/v1/autenticacao/*` aceita CORS com credenciais da origem configurada e o cookie sai `SameSite=None; Secure`; outra origem recusada; em Production nenhum header CORS e `SameSite=Lax` em `tests/Tarsys.Backoffice.IntegrationTests/Seguranca/CookieEntreOrigensTests.cs` — FR-011a
  > Em `CookieEntreOrigensTests.cs`, com `BackofficeFactory.ComoStaging`. Evidência red: Staging sem `Access-Control-Allow-Credentials` e com `SameSite=Lax`; Production devolvia headers CORS na API de autenticação (a política geral de `Cors:Origens` valia para ela).

### Implementação

- [X] T066 [US7] Bloqueio e aviso por e-mail no `Entrar` (data-model.md `Pessoa.ErrosSeguidos`, `Pessoa.BloqueadaAte`) e modelo do e-mail de aviso
  > `Entrar` confere a senha, depois o bloqueio (`Bloqueada`), conta o erro (`auth.bloqueio.*` da empresa → sistema), registra `Bloqueio` e enfileira `ModelosEmail.Bloqueio` para quem tem e-mail; acerto zera.
- [X] T067 [US7] Rate limiting por IP (seção `LimiteTentativas`), `ForwardedHeaders` com `Proxy:RedesConfiaveis` e `AllowedHosts` por ambiente em `src/Tarsys.Backoffice.Api/Seguranca/LimiteTentativas.cs` e `Program.cs` — research R8
  > `LimiteTentativas.cs`: limitador global por caminho e IP (janela deslizante, antes da autenticação, porque o OpenIddict trata o `/connect/token` no middleware de autenticação), 429 `MUITAS_TENTATIVAS` com `Retry-After`; `UseProxyConfiavel` só liga o `ForwardedHeaders` com redes configuradas; `ExigirHostsRestritos` em Production. Limitador e `ForwardedHeaders` são do ASP.NET Core (sem pacote novo).
- [X] T068 [US7] Cookie e CORS da API de autenticação por ambiente (FR-011a) em `src/Tarsys.Backoffice.Api/Seguranca/SessaoLoginCookie.cs`
  > `SessaoLoginCookie.AddSessaoLogin(ambiente)`: `SameSite=None` nos dois cookies só em Staging. `PoliticaCors`: `/api/v1/autenticacao/*` com credenciais para `Cors:Origens` só em Staging; nos outros ambientes, nenhuma política para esse caminho.
- [X] T069 [US7] Gravação do registro de autenticação em todos os casos de uso de autenticação e OIDC (data-model.md `RegistroAutenticacao.OcorreuEm`, `RegistroAutenticacao.EmpresaId`, `RegistroAutenticacao.AcessoId`, `RegistroAutenticacao.Ip`, `RegistroAutenticacao.Navegador`, `RegistroAutenticacao.CorrelationId`)
  > Porta `IOrigemRequest` (IP já corrigido pelo proxy e navegador), implementada na API; `Entrar`, `Sair`, código, ativar e troca leem dela (os comandos não carregam mais IP e navegador). `RevogacaoSessoes` grava `SessaoRevogada` com o motivo (`AcessoAlterado`, `AcessoDesativado`, `SenhaProvisoria`, `SenhaTrocada`). A renovação recusada (`TokenRenovacaoRecusada`) não é gravada: a recusa desfaz a transação, e a FR-027 não a pede.

---

## Phase 9: User Story 6 — Esqueci a senha (P2)

### Testes ⚠️

- [X] T070 [P] [US6] Integração: com e-mail confirmado → 202 e link (1 h) no Mailpit; inexistente ou sem e-mail → mesmo 202 sem e-mail; `redefinir-senha` com o token no corpo troca a senha, invalida o link e derruba todas as sessões; vencido → 410 em `tests/Tarsys.Backoffice.IntegrationTests/Identidade/RedefinicaoSenhaTests.cs` — US6-1 a US6-3, FR-014; redefinir desbloqueia (vindo da T061) e grava `SenhaRedefinida` sem segredo (vindo da T064)
  > Em `RedefinicaoSenhaTests.cs` (7 testes): link no Mailpit e redefinição que derruba o refresh do CRM, troca a senha e grava `SenhaRedefinida` e `SessaoRevogada` (motivo `SenhaRedefinida`) sem token nem senha em registro e log; mesmo 202 para empresa ou usuário inexistente, sem e-mail e com e-mail não confirmado (nenhum token criado); vencido (61 min) e reusado → 410; link novo invalida o anterior; bloqueada recebe o link e redefinir desbloqueia; senha fraca → 400 sem gastar o link; formato inválido → 400. Evidência red: 7 de 7 com 404 (rotas inexistentes).

### Implementação

- [X] T071 [US6] Casos de uso `EsqueciSenha` e `RedefinirSenha`, modelo de e-mail e endpoints em `src/Tarsys.Backoffice.Application/Identidade/Features/Autenticacao/`
  > `RedefinicaoSenha.cs`: `EsqueciSenhaCommand` (sempre sucesso; link só para acesso `Ativo` com e-mail confirmado; validade fixa de 1 h, sem parâmetro novo) e `RedefinirSenhaCommand` (link de redefinição válido e acesso ativo; regras de senha da fase 5; usa o link, desbloqueia, revoga e registra). `ModelosEmail.RedefinicaoSenha`. Endpoints `esqueci-senha` (202) e `redefinir-senha` (204) com CSRF. Unitários em `RedefinicaoSenhaHandlerTests.cs` (10).
- [X] T072 [US6] `docs/front/06-esqueci-a-senha-e-redefinicao.md` fechado
  > Fluxo 06 fechado: condições do link, assunto do e-mail, `regrasSenha` nulo sem sessão, efeitos do 204, limites.

---

## Phase 10: User Story 8 — Serviços do CRM e do Bot (P2)

- [X] T073 [P] [US8] Integração: client credentials `crm-api` → token `aud = BACKOFFICE`, escopo `backoffice.configuracao`, sem `tenant_id`; segredo errado → `invalid_client` em `tests/Tarsys.Backoffice.IntegrationTests/Oidc/ClientCredentialsTests.cs` — US8-1, US8-2
  > Em `ClientCredentialsTests.cs` (7): `crm-api` e `bot-api` → token validado só pelo JWKS com `aud = BACKOFFICE`, `sub` = cliente, escopo de configuração, sem `tenant_id`, `pessoa_id`, `cargo` e `unidades`, sem refresh, 10 min; sem `scope` recebe o de configuração; segredo errado → `invalid_client`; escopo não liberado → 400 (o OpenIddict responde `invalid_request`, não `invalid_scope`: o teste aceita os dois); cliente público não usa o fluxo; token de serviço na API do staff → 403. Evidência red: 5 de 7 (o token passthrough recusava o fluxo com `unsupported_grant_type`). Segredo errado e cliente público já eram barrados pelo OpenIddict.
- [X] T074 [US8] Clientes `crm-api` e `bot-api` com segredo por configuração e tratamento do grant no token passthrough — research R3
  > Clientes confidenciais da configuração já eram cadastrados (fase 2, `Oidc:Clientes:<id>:Tipo = confidencial` e `:Segredo` por secret). Novo: `EmitirTokenServicoQuery` (Application; só `crm-api` e `bot-api`; validade do sistema) com unitários em `EmitirTokenServicoHandlerTests.cs`, e o ramo de client credentials no token passthrough. `docs/contratos/token.md` com o token de serviço definido.

---

## Phase 11: Polish

- [X] T075 [P] Conferir as rotas da API contra `contracts/autenticacao-api.openapi.yaml` e `contracts/staff-acessos-api.openapi.yaml` (teste como o `ContratoStaffTests` da 002) e os fluxos `00`–`08`, `10`, `13` contra a API (Art. VII)
  > `ContratoLoginUnicoTests` (2 testes): 10 operações de autenticação e 8 de acessos iguais ao OpenAPI gerado, nos dois sentidos (`{acao}` expandido pelo enum). Passou de primeira (rotas já existiam); prova de que pega divergência: com `excluir` no enum do contrato, falha. Fluxos 00–08, 10 e 13 conferidos contra rotas e records (ver revisao.md).
- [X] T076 [P] `docs/contratos/token.md` e `erros.md` finais; aviso aos repositórios do CRM e do Bot (formato do token, clientes e escopos, regra de renovação) — sem push em outros repositórios sem o OK do Lucas
  > `token.md` (rotação de chave e escopos definidos), `erros.md` (`invalid_client`, `invalid_request`), [aviso-crm-bot.md](aviso-crm-bot.md). Nada enviado a outros repositórios.
- [X] T077 [P] `docs/padroes/README.md` (módulo Identidade, passthrough OIDC, comandos de linha) e `docs/processo/homologacao-render.md` (secrets novos)
  > `docs/padroes/README.md` (módulo Identidade) e `homologacao-render.md` (variáveis da 003, SMTP obrigatório, rotação, primeiro staff sem Shell). `criar-staff` testado do PC contra o banco do ambiente da T080: convite entregue pelo container; staff ativo → `CONFLITO`.
- [X] T078 SQL idempotente das migrações em `specs/003-login-unico/sql/` revisado (Art. VIII)
  > `sql/comum.sql` e `sql/identidade.sql`, revisados (só CREATE; segredos só como hash) e aplicados duas vezes num Postgres vazio depois do SQL da 001, sem erro.
- [X] T079 Revisão de segurança em `specs/003-login-unico/revisao.md` (Art. XI): hash, códigos e tokens só como hash, tempo igual, bloqueio, rate limiting, CSRF, cookies por ambiente, chaves, token do convite fora da URL, forwarded headers, chave do staff só fora de Production
  > [revisao.md](revisao.md). Achado corrigido com o OK do Lucas: o `esqueci-senha` diferia no tempo (7,9 ms x 4,0 ms) entre acesso existente e inexistente; agora responde em no mínimo 300 ms, com teste (red: 14,7 ms antes da mudança).
- [X] T080 Rodar o cenário do "Pronto quando" do [quickstart](quickstart.md) contra a imagem Docker em Staging
  > Rodado em 2026-12-03: imagem em Staging atrás de um proxy simulado (rede Docker), Postgres 18 e Mailpit; os 11 passos verdes, inclusive o ocioso real de 5 min. Detalhes em [revisao.md](revisao.md#t080--cenário-do-pronto-quando-rodado-em-2026-12-03).

---

## Dependências e ordem

- Setup (1) exige o G2 com os pacotes aprovados → Foundational (2) → histórias.
- **US1** depende da fase 2. **MVP.**
- **US2**, **US3**, **US5**, **US7** dependem da US1 (fluxo de login e OIDC). Podem correr em paralelo entre si depois dela, com cuidado no `AutenticacaoController` (mesmo arquivo: uma de cada vez).
- **US4** depende da US1 (login do staff) e da US3 (convite e senha provisória).
- **US6** depende da US3 (token de uso único). **US8** depende da fase 2.
- Polish depois das histórias.

## Paralelismo

```text
Fase 2: T005–T012 juntos; T017–T019 em paralelo depois de T013–T016
US1:    T022–T027 juntos
US2/US3/US5/US7: testes de cada uma juntos; implementação em série no AutenticacaoController
US8:    pode correr junto com qualquer história depois da fase 2
```

## Estratégia

1. MVP: fases 1–2 + US1 (colaborador entra no CRM; token validado só pelo JWKS).
2. US2 + US3 + US4: administrador com código, primeiro acesso, staff operando com login (piloto pode começar).
3. US5 + US7: sessões e proteção da tela (fecham o "Pronto quando").
4. US6, US8 e o acabamento.
