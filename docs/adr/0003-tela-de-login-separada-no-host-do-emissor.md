# ADR-0003: Tela de login separada, no mesmo endereço do emissor, com OpenIddict em passthrough

## Status
Aceita

## Data
2026-11-26

## Contexto
O Backoffice é só backend, e as telas ficam em outro projeto **[Lucas]**. Mesmo assim, o login único precisa de uma tela onde a senha é digitada num lugar só, e de uma sessão que deixe a pessoa entrar em todos os produtos sem digitar de novo ([visão §4.2](../produto/visao-e-arquitetura.md)).

## Decisão
- O front de login é um projeto separado, publicado em `login.tarsys.com.br`. **[Lucas, 26/11]**
- O proxy desse mesmo host encaminha `/connect/*`, `/.well-known/*` e `/api/*` para o Backoffice. A ferramenta de proxy fica para quem implementa. **[Builder]**
- O endpoint de autorização do OpenIddict roda em modo *passthrough*: sem sessão, redireciona para a rota do front de login; com sessão, emite o código.
- Os fronts dos produtos usam Authorization Code + PKCE como clientes públicos (`crm-web`, `bot-web`, `backoffice-web`), com refresh token rotativo. **[Proposta]**
- O cookie de sessão de `login.tarsys.com.br` é httpOnly, Secure e `SameSite=Lax`. A API de login tem proteção contra CSRF. **[Proposta]**
- Até o domínio `tarsys.com.br` ser registrado, o desenvolvimento usa `localhost`. **[Lucas, 26/11]**

## Alternativas consideradas
- **Cada front pede a senha e manda ao Backoffice (password grant):** cada produto refaz a tela, não há login único de verdade, e o grant saiu das recomendações atuais de OAuth.
- **Telas servidas pelo próprio Backoffice (Razor):** caminho mais curto com o OpenIddict, mas contradiz "só backend".

## Consequências
- (+) Backoffice 100% backend; fluxo OIDC padrão; a senha só é digitada em um lugar.
- (−) O proxy precisa servir o front e a API no mesmo host, e o front de login vira uma dependência de entrega em dezembro.

## Artigos da constituição relacionados
Art. V (exceção dos endpoints `/connect/*`), XI
