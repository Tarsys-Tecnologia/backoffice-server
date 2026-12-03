# Revisão da feature 003 — Login único

Registro das verificações da fase final (T075–T080). Provas de "teste falha pelo motivo certo" de cada história estão sob as tasks no [tasks.md](tasks.md).

## T075 — API contra os contratos e contra os fluxos do front (Art. VII)

- **Rotas e métodos:** teste automático `ContratoLoginUnicoTests` compara as operações de [`autenticacao-api`](contracts/autenticacao-api.openapi.yaml) (10) e de [`staff-acessos-api`](contracts/staff-acessos-api.openapi.yaml) (8) com o OpenAPI gerado, nos dois sentidos. O `{acao}` do contrato (enum `desativar`, `reativar`, `reenviar-convite`) é comparado valor a valor com as rotas reais (`{acao}` restrito por regex + `reenviar-convite`). Prova: acrescentando `excluir` ao enum do contrato, o teste falha. O OIDC (`/connect/*`, fora do OpenAPI) segue [`oidc.md`](contracts/oidc.md) e é coberto pelos testes de fluxo (`Oidc/*`).
- **Fluxos do front 00–08, 10 e 13:** todas as rotas citadas existem com o mesmo método; os campos dos corpos (`codigoEmpresa`, `usuario`, `senha`, `codigo`, `token`, `novaSenha`, `senhaAtual`) e das respostas (`etapa`, `emailMascarado`, `csrf`, `regrasSenha { tamanhoMinimo, tamanhoMaximo }`, `validaAte`, `senhaProvisoria`) batem com os records da API. As rotas `/api/v1/acessos*` citadas em 04 e 05 são da área "Minha empresa" (fluxo 09, spec 005) e já estão marcadas assim.

## T076 — Contratos com os produtos

- [`token.md`](../../docs/contratos/token.md): rotação da chave de assinatura e escopos `crm`/`bot`/`offline_access` passaram de **[Proposta]** a **[Definido na 003]**. A regra de rotação foi conferida na imagem (T080): com dois certificados, os dois vão para o JWKS e assina o que vence por último (não "o primeiro", como dizia o research R3, já corrigido).
- [`erros.md`](../../docs/contratos/erros.md): `invalid_client` e `invalid_request` do client credentials.
- [Aviso ao CRM e ao Bot](aviso-crm-bot.md): formato do token, clientes e escopos, renovação só com atividade, token de serviço. **Não enviado** a outros repositórios: depende do OK do Lucas.

## T077 — Padrões e homologação

- [`docs/padroes/README.md`](../../docs/padroes/README.md): seção do módulo Identidade (pessoa x acesso, segredos só como hash, recusa como sucesso, `IOrigemRequest`, revogação com motivo, passthrough OIDC, cookies e CSRF, limite por IP, chaves, comandos de linha).
- [`docs/processo/homologacao-render.md`](../../docs/processo/homologacao-render.md): variáveis da 003 (seção 3.1), SMTP obrigatório para haver login, rotação de chave e **primeiro staff sem Shell** (seção 5): `criar-staff` rodando no PC contra o banco do Render, em Staging, com os mesmos certificados do serviço. Testado contra o ambiente local da T080: staff criado do PC; convite cifrado na fila e **entregue pelo container** (prova de que o certificado da Data Protection tem de ser o mesmo); segunda execução com staff ativo → `CONFLITO`. Detalhes que só apareceram no teste e foram para a doc: `--no-launch-profile` (senão o `dotnet run` força Development), `Oidc__Emissor` obrigatório mesmo no comando, e `gerar-certificado` pela dll sem ambiente cai em Production e pede certificado (por isso a doc usa `dotnet run`). Não testado contra o Render real (SSL da conexão externa).

## T078 — SQL das migrações (Art. VIII)

Gerado com `dotnet ef migrations script <anterior> <da 003> --idempotent` para os dois contextos que mudaram: [`sql/comum.sql`](sql/comum.sql) (`AdicionarChavesDataProtection`) e [`sql/identidade.sql`](sql/identidade.sql) (`AdicionarIdentidade`). `Gestao` não mudou na 003 (os parâmetros `auth.*` vieram na 002).

Revisado: só `CREATE TABLE` (`ChaveDataProtection`; `Pessoa`, `Acesso`, `AcessoProduto`, `AcessoUnidade`, `SessaoLogin`, `CodigoVerificacao`, `TokenUsoUnico`, `RegistroAutenticacao` e as quatro tabelas do OpenIddict), `CREATE INDEX` (únicos `IX_Acesso_EmpresaId_Usuario`, `IX_TokenUsoUnico_HashToken`, `IX_OidcAplicacao_ClientId`, `IX_OidcEscopo_Name`, `IX_OidcToken_ReferenceId`) e o `INSERT` no histórico. FKs só dentro do schema. Nenhum `DROP`, `RENAME` ou `ALTER` destrutivo. Colunas sensíveis: `HashSenha`, `HashCodigo`, `HashToken` (SHA-256, 64 caracteres); `RegistroAutenticacao` não tem coluna para senha, código ou token. Aplicado num Postgres 18 vazio na ordem 001 → 003 → 003 de novo: sem erro, 4 migrações no histórico.

## T079 — Revisão de segurança (Art. XI)

| Item | Situação |
|---|---|
| Hash da senha | OK: hasher do Identity (PBKDF2), sem `UserManager` (ADR-0014). Senhas comuns recusadas; tamanho mínimo por empresa |
| Códigos e tokens só como hash | OK: código do 2FA (6 dígitos, `RandomNumberGenerator`), convite e redefinição (32 bytes aleatórios) gravados só como SHA-256; uso único; reenvio invalida os anteriores. Código com no máximo 5 tentativas. Segredos dos clientes OIDC guardados com hash pelo OpenIddict |
| Nada sensível em log, auditoria ou registro | OK, com teste (`NadaSensivelTests`: fluxo completo sem senha, código, token nem segredo em log, auditoria ou `RegistroAutenticacao`). Conferido de novo na T080 no banco da imagem |
| Mensagem e tempo iguais no `entrar` | OK, com teste (`TempoRespostaTests`): empresa ou usuário inexistente, senha errada, desativado, bloqueado → mesma resposta; usuário inexistente confere a senha contra um hash fictício |
| Bloqueio | OK, com teste (`BloqueioTests`): 5 erros → 15 min (parâmetros), senha certa durante o bloqueio → `CREDENCIAIS_INVALIDAS`, e-mail de aviso; redefinir a senha desbloqueia. Na T080 também |
| Limite por IP | OK, com teste (`LimiteTentativasTests`): 429 `MUITAS_TENTATIVAS` + `Retry-After`, por caminho e IP, inclusive `/connect/token`. Na T080, por trás do "proxy": IPs diferentes não se afetam |
| Forwarded headers | OK, com teste: `X-Forwarded-For` só vale de rede em `Proxy:RedesConfiaveis`; fora dela, ou sem a configuração, é ignorado. Na T080 o registro gravou o IP do cliente, não o do proxy. **Pendente para o Render:** confirmar o CIDR do proxy deles |
| AllowedHosts | OK, com teste: Production não sobe com `*`; host fora da lista → 400 |
| CSRF | OK, com teste (`CsrfECookiesTests`): antiforgery de duplo envio em todos os POSTs de `/api/v1/autenticacao/*`; sem o header → 400 |
| Cookies por ambiente | OK, com teste (`CookieEntreOrigensTests`, `CsrfECookiesTests`): sempre `HttpOnly` e `Secure`; sessão `Lax` e CSRF `Strict`, exceto Staging (`None` nos dois, para o front em outra origem, com CORS de credenciais só para `/api/v1/autenticacao/*` e só para as origens configuradas) |
| Chaves | OK: chaves da Data Protection no banco, cifradas pelo certificado, com teste (`DataProtectionTests`: outra instância lê o que a primeira protegeu); certificados do OIDC por configuração. Staging e Production não sobem sem eles: **sem teste automático**, observado na T080 (a dll sem ambiente, que vale Production, parou com "Defina DataProtection:Certificado"). Access token assinado (RS256), não criptografado (decisão do ADR-0004); códigos e refresh tokens internos do OpenIddict criptografados |
| Token do convite fora da URL | OK: as chamadas levam o token no corpo (`POST /convite`, `/ativar`, `/redefinir-senha`); a URL da API nunca tem o token. O link do e-mail tem o token na query da **tela** do front (inevitável num link de e-mail); vale 72 h (convite) ou 1 h (redefinição) e é de uso único |
| Chave provisória do staff só fora de Production | OK, com teste (`ChaveStaffTests`: em Production, 401 mesmo com a chave certa). O staff passa a entrar pelo login (`backoffice-web`) |
| Refresh token | OK, com teste: rotativo, sem tolerância de reuso (`SetRefreshTokenReuseLeeway(0)`): reuso revoga a família; ocioso e máximo por cargo; logout derruba todos os produtos da sessão |
| Client credentials | OK, com teste: só `crm-api`/`bot-api`, segredo conferido pelo OpenIddict, escopo limitado a `backoffice.configuracao`, sem `tenant_id`; o token não abre a API do staff (403) |

**Achado corrigido (decisão do Lucas: "Sim, tempo mínimo fixo"):** o "esqueci a senha" respondia sempre 202, mas não em tempo igual: na imagem, mediana de 7,9 ms quando o acesso existe (gera link e enfileira e-mail) contra 4,0 ms quando não existe. A spec só exigia tempo igual no `entrar` (FR-007). Agora o endpoint responde em pelo menos 300 ms (relógio real, na borda da API), com teste `TempoRespostaTests.EsqueciSenha_ExistenteEInexistente_202ETempoIndistinguivel` (12 chamadas por caso: mínimo ≥ 290 ms, diferença das medianas < 50 ms e < 20%). Red: "found 14.739" ms antes do tempo mínimo. Na imagem reconstruída: 304,9 ms (existe) x 304,8 ms (não existe), 16 pedidos de cada.

**Menor:** `CriarStaffHandler` recebe `IGestaoConsulta` sem usar (`_ = gestao;`). Sem efeito; limpar quando mexer no arquivo.

## T080 — Cenário do "Pronto quando" (rodado em 2026-12-03)

Ambiente que imita o Render: rede Docker `172.31.0.0/16` com Postgres 18, Mailpit e a imagem do `Dockerfile` (`tarsys-backoffice:003-local`) em **Staging**, com certificados gerados pelo `gerar-certificado` (dois de assinatura), `Proxy__RedesConfiaveis__0` = a rede e os pedidos chegando com `X-Forwarded-For`/`X-Forwarded-Proto` como do proxy. Roteiro em Node fora do repositório, seguindo o quickstart:

1. Staff criado pelo `criar-staff` do PC, aceitou o convite (`/convite`, `/ativar`), entrou pelo `backoffice-web` com o código do e-mail: token `aud = BACKOFFICE`, `cargo = StaffTarsys`, `amr = ["pwd","otp"]`, validado só com o JWKS.
2. Empresa do piloto, licenças Trial do CRM e do Bot, administradora com convite.
3. Colaborador sem e-mail, senha provisória.
4. Colaborador: `entrar` → `TrocarSenha` → troca → token do CRM validado só com o JWKS (`iss`, `aud = CRM`, `tenant_id`, `cargo = Colaborador`, `unidades`).
5. Administradora aceitou o convite e entrou com o código: `amr = ["pwd","otp"]`.
6. Staff desativou o colaborador → `entrar` → `CREDENCIAIS_INVALIDAS`; renovação → `invalid_grant`.
7. Ocioso do colaborador reduzido para 5 min na empresa; depois de 5 min e 20 s sem renovar → `invalid_grant`.
8. Mesma sessão abriu o Bot sem senha; `/connect/logout` pelo CRM → renovação no Bot recusada (`invalid_grant`).
9. 5 senhas erradas → bloqueio; senha certa → `CREDENCIAIS_INVALIDAS`; e-mail de aviso chegou.
10. Rajada de `entrar` → 429 `MUITAS_TENTATIVAS` com `Retry-After`; outro IP seguiu normal.
11. `RegistroAutenticacao`: `Bloqueio`, `CodigoEnviado`, `ConviteAceito`, `LoginFalha`, `LoginSucesso`, `Saida`, `SenhaTrocada`, `SessaoRevogada`, com o IP real dos clientes e sem nenhuma senha.

Observações: no primeiro deploy (banco vazio) o log traz três `Failed executing DbCommand` do EF procurando o histórico de migrações antes de criá-lo, e um aviso do Npgsql sobre `libgssapi_krb5`; os dois são esperados e estão na doc do Render. Rodar o roteiro duas vezes em menos de 60 s com os mesmos IPs bate no limite por IP (o limitador funcionando); o roteiro sorteia os IPs.
