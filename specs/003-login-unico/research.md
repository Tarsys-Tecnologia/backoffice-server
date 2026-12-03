# Research: Login único (003)

Decisões de implementação da spec 003. Legenda: **[Lucas]**, **[Proposta]**, **[Builder]** como na spec.

## R1. Pacotes novos (Art. IX — aprovação do Lucas no G2)

| Pacote | Versão | Projeto | Licença | Para quê |
|---|---|---|---|---|
| `OpenIddict.AspNetCore` | 7.10.0 | Api | Apache-2.0 | Servidor OIDC (authorize, token, logout, revoke, discovery, JWKS) e validação dos tokens que ele mesmo emite na API do staff. Traz `Microsoft.IdentityModel.JsonWebTokens` 8.23.0 (MIT) de forma transitiva |
| `OpenIddict.EntityFrameworkCore` | 7.10.0 | Infrastructure | Apache-2.0 | Tabelas do OpenIddict (aplicações, autorizações, tokens, escopos) no `IdentidadeDbContext` |

Os dois suportam `net10.0`. **Nada mais**: rate limiting, antiforgery, cookie de sessão, hash de senha e CORS são do ASP.NET Core (framework compartilhado), sem pacote.

Item de dados (não é pacote, mas pede aprovação por ser download): **lista de senhas comuns** — ver R6.

## R2. ASP.NET Core Identity: só o hash e a validação de senha, sem `UserManager` nem as tabelas do Identity **[Proposta — muda a ADR-0002, decisão do Lucas]**

- **Decisão:** usar do ASP.NET Core Identity o `PasswordHasher` (PBKDF2, formato V3, com rehash automático quando o formato evoluir) e a ideia dos validadores de senha, implementados como portas (`IHashSenha`) com o adaptador na API (o framework compartilhado já traz o Identity; **sem pacote novo**). Pessoa, bloqueio, 2FA por e-mail e tokens de uso único ficam em entidades próprias do domínio (`Pessoa`, `Acesso`, `CodigoVerificacao`, `TokenUsoUnico`).
- **Por quê:**
  1. O domínio fica sem dependência externa (constituição: Domain não depende de nada); `Pessoa : IdentityUser` puxaria o Identity para o Domain.
  2. O `UserManager` grava sozinho (`SaveChanges`) e quebraria a transação única do request (`UnidadeDeTrabalho`, auditoria, outbox).
  3. As regras são nossas e não batem com as do Identity: bloqueio e validades por **parâmetro** e por empresa, 2FA por código no e-mail **por acesso**, convite e redefinição a partir do acesso (código + usuário), nunca por e-mail (ADR-0005 já previa "não dá para usar os fluxos prontos do Identity que buscam por e-mail").
  4. Menos tabelas sem uso (`AspNetUserLogins`, `AspNetUserTokens`, papéis).
- **Alternativa:** Identity completo (`IdentityUser<Guid>`, `UserOnlyStore` com `AutoSaveChanges = false`, mapeamento das tabelas no `IdentidadeDbContext`). Funciona, mas leva o Identity ao Domain ou cria uma cópia `Pessoa` ↔ `IdentityUser`, e o bloqueio e o 2FA do Identity teriam de ser contornados.
- **Efeito:** a ADR-0002 passa a dizer "OpenIddict + hash de senha do ASP.NET Core Identity"; nova ADR-0014 registra a troca. **Pedir ao Lucas no G2.**

## R3. OpenIddict: servidor em passthrough, tokens e clientes **[Proposta, sobre ADR-0002/0003/0004]**

- Endpoints: `/.well-known/openid-configuration`, `/.well-known/jwks`, `/connect/authorize`, `/connect/token`, `/connect/logout`, `/connect/revoke`. Authorize, token e logout em **passthrough** (controller próprio, fino, que chama handlers testáveis).
- Fluxos: Authorization Code + PKCE obrigatório (clientes públicos), refresh token, client credentials (`crm-api`, `bot-api`). `DisableAccessTokenEncryption()` (JWT assinado, ADR-0004). Refresh tokens **rotativos** (padrão do OpenIddict; reuso revoga a cadeia).
- Claims do access token exatamente as do contrato `docs/contratos/token.md`; `aud` vem do cliente (`crm-web` → `CRM` ...). Destinos: no access token só as claims do contrato; no id token `sub`, `name`, `preferred_username`.
- **Clientes** cadastrados na subida a partir da configuração (`Oidc:Clientes:<id>` com `RedirectUris`, `PostLogoutRedirectUris`, `Origens`; segredo dos confidenciais por variável de ambiente), com *upsert* idempotente. Nada de URL de ambiente no código.
- **Chaves:** em Staging e Production, certificados X.509 de **assinatura** e de **criptografia** (esta para os tokens internos do OpenIddict: códigos e refresh) vindos de configuração (`Oidc:Certificados:Assinatura`, `:Criptografia`, PFX em base64 + senha, por secret). Mais de um certificado de assinatura = rotação: todos aparecem no JWKS e assina o que vence por último (regra do OpenIddict; conferido na T080). Em Development e Testes: chaves efêmeras ou de desenvolvimento. Um comando `gerar-certificado` (mesmo executável, R9) gera o PFX em base64 para o Lucas colocar no secret. **[Proposta]**
- Limpeza de tokens e autorizações vencidos: `BackgroundService` diário chamando o *prune* do OpenIddict (sem Quartz, sem pacote).
- **Alternativa:** Duende IdentityServer (licença paga), Keycloak (outro serviço para operar; ADR-0002 já recusou).

## R4. Sessão de login e etapas **[Proposta]**

- `SessaoLogin` (entidade nossa, schema `identidade`): acesso, início, última atividade, etapa pendente (`CodigoEmail`, `TrocarSenha` ou nenhuma), `amr`, encerrada em. O cookie `tarsys.sessao` (cookie authentication do ASP.NET Core, protegido pelo Data Protection) carrega só o id da sessão e a etapa.
- `entrar` cria a sessão; com etapa pendente o authorize **não** emite código. `codigo` e `trocar-senha` concluem a etapa. A sessão de login segue o mesmo ocioso e máximo do cargo (R5).
- Cada autorização do OpenIddict guarda o id da sessão de login numa claim (`sessao_id`, só interna, não vai no access token). Logout e revogações encerram a sessão e revogam as autorizações dela.

## R5. Ocioso, máximo e renovação **[Proposta, nota da visão §7.5]**

- No token passthrough, a cada `refresh_token`: carrega a sessão de login e o acesso; recusa (`invalid_grant`) se a sessão está encerrada, se passou do **máximo** do cargo desde o início, se passou do **ocioso** desde a última renovação, se o acesso não está `Ativo`, se o produto deixou de estar liberado ou se a licença ficou `Cancelada`. Senão, atualiza a última atividade e emite o novo par.
- Validades por principal: refresh token com validade = ocioso do cargo (deslizante), access token = `auth.tokenAcesso.minutos`. Parâmetros lidos pelo resolvedor da 001 (empresa → sistema).
- Relógio pelo `TimeProvider` (testes com `FakeTimeProvider`).

## R6. Política de senha e lista de senhas comuns **[Proposta; o download pede OK do Lucas]**

- Tamanho mínimo pelo parâmetro; sem exigir símbolos; recusa senha igual ao usuário (sem diferenciar maiúsculas) e senha da lista de comuns.
- **Lista:** arquivo de texto embutido no assembly. Proposta: `10k-most-common.txt` do projeto SecLists (licença MIT, Daniel Miessler), mais umas dezenas de senhas óbvias em português (`senha123`, `mudar123`, nome da empresa...). Baixar o arquivo exige o OK do Lucas (download de terceiro). **Alternativa:** lista curta escrita à mão (~200 senhas), sem download, menos eficaz.

## R7. Código do e-mail, convite e redefinição **[Proposta]**

- Código: 6 dígitos de gerador criptográfico; guardado como hash (SHA-256 com o id do registro como sal); tentativas contadas no registro; reenvio só depois de 60 s (`MUITAS_TENTATIVAS` com `Retry-After`). Um código vivo por sessão de login.
- Convite e redefinição: token aleatório de 32 bytes (Base64Url) no link; guardado só o hash SHA-256; uso único; reenvio invalida os anteriores do mesmo acesso e finalidade. As chamadas levam o token **no corpo**: `POST /api/v1/autenticacao/convite` (dados para a tela) e `POST /ativar`, `POST /redefinir-senha` (pendência 1 da 001).
- E-mails pela fila da 001 (cifrada), com os textos em `Email/Modelos`.

## R8. Segurança da tela **[Proposta; limites: Builder]**

- **Mensagem única e tempo:** acesso não encontrado → o hash de uma senha fixa é calculado do mesmo jeito; todas as recusas saem pelo mesmo caminho e o mesmo erro. Teste mede a diferença de tempo entre os casos (SC-003) com margem estatística.
- **Bloqueio:** contador de erros seguidos na `Pessoa`; ao chegar em `auth.bloqueio.tentativas`, `BloqueadaAte = agora + auth.bloqueio.minutos` e aviso por e-mail. Acerto zera. Redefinir a senha desbloqueia.
- **Rate limiting** (middleware do ASP.NET Core, por IP já corrigido pelo forwarded headers): `entrar` 10/min, `codigo` 10/min, `codigo/reenviar` 5/min, `esqueci-senha` 5/min, `ativar`/`redefinir-senha`/`convite` 10/min, `/connect/token` 30/min. Janela deslizante. Resposta 429 `MUITAS_TENTATIVAS` com `Retry-After`. Valores em `appsettings` (seção `LimiteTentativas`), por ser operação e não regra de negócio.
- **CSRF:** antiforgery do ASP.NET Core; token devolvido em `GET /sessao`, header `X-CSRF-TOKEN` em todo `POST` de `/api/v1/autenticacao/*`; erro como 400 `VALIDACAO` com `errors.csrf` (fluxo `00` §3).
- **Cookies:** `tarsys.sessao` e `tarsys.csrf` com `HttpOnly`, `Secure`; `SameSite=Lax`/`Strict` em Production e Development; `SameSite=None` **só em Staging** (FR-011a), com CORS com credenciais para `Cors:Origens` em `/api/v1/autenticacao/*`. Teste prova que Production não abre.
- **Registro de autenticação:** tabela `identidade.RegistroAutenticacao`, gravada na mesma transação; motivo interno (ex.: `SenhaErrada`, `Bloqueada`, `AcessoDesativado`) só no registro, nunca na resposta. Retenção mínima de 6 meses, sem limpeza nesta feature.
- **Proxy:** `ForwardedHeaders` com `X-Forwarded-For` e `X-Forwarded-Proto` aceitos só de `Proxy:RedesConfiaveis` (em Staging no Render, a rede do próprio Render, configurada); `AllowedHosts` por ambiente. HSTS e redirecionamento para HTTPS ficam no proxy.

## R9. Comandos de linha **[Lucas: primeiro staff; Proposta: o resto]**

- O mesmo executável da API aceita comandos: `dotnet Tarsys.Backoffice.Api.dll criar-staff --nome "..." --usuario "..." --email "..."` e `gerar-certificado`. Rodam, imprimem o resultado e saem, sem subir o servidor. No Render, pelo *shell* do serviço; na VPS, `docker compose run`.
- `criar-staff` usa o mesmo caso de uso da API (convite, auditoria com autor "sistema (linha de comando)"), e recusa se já existe `StaffTarsys` ativo.

## R10. Acesso do staff à API **[Lucas: chave até a 005]**

- Esquema `Bearer` da validação do OpenIddict (tokens que ele mesmo emitiu, validação local) e o esquema `ChaveStaff` da 002. A política `Staff` aceita qualquer um dos dois: token com `aud = BACKOFFICE`, cliente `backoffice-web` e `cargo = StaffTarsys`; ou a chave fora de Production. Uso da chave gera log de aviso (sem a chave).
- `UsuarioDoRequest` passa a ler `sub` e `name` do token; com a chave continua "staff (chave provisória)".

## R11. Módulos e consulta à Gestao **[Proposta, Art. III]**

- Identidade consulta empresa (por código, ativa), unidades e licenças pela interface `IGestaoConsulta` (Application, `Gestao/Contratos`), implementada na Infrastructure sobre o `GestaoDbContext`. Sem FK entre schemas; `Acesso.EmpresaId` e `AcessoUnidade.UnidadeId` são só ids. O teste de fronteira de módulos passa a permitir só essa interface.

## R12. Data Protection persistido e protegido **[Proposta, pendência 2 da 001]**

- Chaves do Data Protection em tabela própria (`comum."ChaveDataProtection"`) por um `IXmlRepository` nosso (~30 linhas, **sem pacote**), cifradas com certificado (`DataProtection:Certificado`, PFX base64 por secret) em Staging e Production. Development e Testes seguem com diretório local.
- Por que no banco: o disco do Render é efêmero; no banco sobrevive a deploy e restart (SC-008), e a VPS ganha o mesmo comportamento sem volume extra.

## R13. Escopo do que fica para depois

- Evento `AcessoRevogado` e desativar empresa: 004. Área "Minha empresa": 005 (os casos de uso de acessos desta feature serão reaproveitados com as regras de gerente). Modo suporte (`act`): 006. Credenciais de integração por empresa e produto: depois.
