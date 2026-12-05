# Fluxos para o front

O back e o front são projetos separados. Esta pasta descreve, **para quem implementa as telas e nunca leu o código do back**, todos os fluxos que dependem do Backoffice, do schema ao detalhe técnico: sequência, URLs e headers, schema completo de pedido e resposta, cookies, CORS, OIDC, claims, tempos de sessão, cada erro com o que a tela deve fazer, limites de tentativa, diagramas e estados de tela. A regra está na [constituição, Art. VII](../../.specify/memory/constitution.md): **toda feature que cria ou muda um fluxo atualiza o arquivo dele no mesmo PR**, nesse nível de detalhe. **[Lucas, 26/11]**

**Comece por [00 — Referência técnica comum](00-referencia-comum.md)**: endereços, cookies, CSRF, CORS, formato de erro, limites, OIDC (PKCE, armazenamento de tokens) e leitura do token. Cada fluxo repete o que é dele e aponta para lá o que é comum.

Os fronts que usam estes fluxos:

| Front | Endereço | Cliente OIDC | O que faz |
|---|---|---|---|
| Front de login | `login.tarsys.com.br` | — (usa a API de autenticação no mesmo host) | Tela de login, código do e-mail, primeiro acesso, troca e redefinição de senha |
| Área "Minha empresa" | `login.tarsys.com.br` (mesmo front) | `conta-web` | Gestão de acessos por Administrador e Gerente |
| Front do CRM | a definir | `crm-web` | Entra pelo login único |
| Front do Bot | a definir | `bot-web` | Entra pelo login único |
| Painel do staff | a definir | `backoffice-web` | Cadastro interno da Tarsys |

## Como ler cada fluxo

Todo arquivo tem as mesmas seções: **Quando acontece**, **Diagrama** (mermaid), **Estados da tela**, **Passo a passo**, **Endpoints** (método, URL, headers, schema de pedido e resposta campo a campo), **Erros e o que a tela faz**, **Sessão e tempos**, e **Situação**.

A situação de cada ponto vem marcada:
- **[Definido]**: decidido e já no contrato ([`docs/contratos/`](../contratos/README.md)) ou na visão.
- **[Proposta]**: proposta do back, aceita até ser contestada. Pode mudar na spec da feature indicada.
- **[Spec NNN]**: o detalhe é fechado na spec dessa feature, e o arquivo é atualizado nela.

## Índice

| # | Fluxo | Feature | Situação |
|---|---|---|---|
| 00 | [Referência técnica comum](00-referencia-comum.md) | 001, 003 | Proposta, fechada na 001 e na 003 |
| 01 | [Entrar num produto (OIDC + PKCE)](01-entrar-num-produto-oidc.md) | 003 | Definido no desenho, detalhes na 003 |
| 02 | [Login com código da empresa, usuário e senha](02-login-codigo-empresa-usuario-senha.md) | 003 | Definido no desenho, detalhes na 003 |
| 03 | [Código por e-mail (2FA)](03-codigo-por-email-2fa.md) | 003 | Definido no desenho, detalhes na 003 |
| 04 | [Primeiro acesso por convite](04-primeiro-acesso-por-convite.md) | 003 | Proposta |
| 05 | [Senha provisória e troca obrigatória](05-senha-provisoria-e-troca-obrigatoria.md) | 003 | Proposta |
| 06 | [Esqueci a senha e redefinição](06-esqueci-a-senha-e-redefinicao.md) | 003 | Definido no desenho, detalhes na 003 |
| 07 | [Renovação do token e tempos de sessão](07-renovacao-do-token-e-sessao.md) | 003, 004 | Definido; revogação pelos produtos na 004 |
| 08 | [Sair](08-sair.md) | 003 | Definido no desenho, detalhes na 003 |
| 09 | [Minha empresa: gestão de acessos](09-minha-empresa-gestao-de-acessos.md) | 005 | Proposta |
| 10 | [Staff: empresas clientes](10-staff-empresas.md) | 002, 004 | Criar, editar, consultar, desativar e reativar implementados |
| 11 | [Staff: unidades da empresa](11-staff-unidades.md) | 002 | Incluir, renomear, desativar e reativar implementados |
| 12 | [Staff: licenças das empresas](12-staff-licencas.md) | 002, 004 | Registrar, editar, mudar situação e reenviar provisionamento implementados |
| 13 | [Staff: acessos das empresas](13-staff-acessos.md) | 003, 004 | Definir administrador, criar, editar, desativar, reativar, senha provisória, reenviar convite; `AcessoRevogado` aos produtos (004) |
| 14 | [Staff: entregas com falha](14-staff-entregas-com-falha.md) | 004 | Listar e reenviar (um e por destino) implementados |

Ainda sem arquivo: modo suporte do staff (006, só para o painel do staff e os fronts dos produtos) e telas do staff de cadastro (002). Entram quando as specs forem escritas.

## Regras que valem para todos os fluxos

- **Base:** a API de autenticação fica em `https://login.tarsys.com.br/api/v1/autenticacao/...` e o OIDC em `https://login.tarsys.com.br/connect/...`. No mesmo host, sem CORS. Em desenvolvimento, `https://localhost:5001`.
- **Sessão do login:** cookie httpOnly, Secure, `SameSite=Lax`, gravado pelo Backoffice. O front nunca lê nem guarda esse cookie: só chama a API com `credentials: "include"`.
- **CSRF:** os `POST` da API de autenticação exigem o token antiforgery. **[Proposta]** O front pega o token em `GET /api/v1/autenticacao/sessao` (campo `csrf`) e manda no header `X-CSRF-TOKEN`. Formato exato: **[Spec 003]**.
- **Erros:** ProblemDetails com `code` estável. A tela trata pelo `code`, nunca pelo texto de `title` ou `detail`. Catálogo: [`docs/contratos/erros.md`](../contratos/erros.md). Mostre o `correlationId` em erro 500 ("informe este código ao suporte").
- **Tokens dos produtos:** o access token vale 10 minutos e é validado pelo produto. O front guarda o access token **em memória** e o refresh token como o cliente OIDC recomendar. **[Proposta]** O que o token traz: [`docs/contratos/token.md`](../contratos/token.md).
- **Nunca** guardar senha, código do e-mail ou link de uso único em `localStorage`, log ou analytics.
