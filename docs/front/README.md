# Fluxos para o front

O back e o front são projetos separados. Esta pasta descreve, **para quem implementa as telas e nunca leu o código do back**, todos os fluxos que dependem do Backoffice, do schema ao detalhe técnico: sequência, URLs e headers, schema completo de pedido e resposta, cookies, CORS, OIDC, claims, tempos de sessão, cada erro com o que a tela deve fazer, limites de tentativa, diagramas e estados de tela. A regra está na [constituição, Art. VII](../../.specify/memory/constitution.md): **toda feature que cria ou muda um fluxo atualiza o arquivo dele no mesmo PR**, nesse nível de detalhe. **[Lucas, 26/11]**

**Para entender o login de ponta a ponta** (o que é `login.tarsys.com.br`, o que acontece depois que a pessoa entra e o dia a dia de quem já tem cadastro), leia o [**Em resumo** do fluxo 02](02-login-codigo-empresa-usuario-senha.md#em-resumo-leia-isto-primeiro).

**Depois, passe pelo [Guia rápido](#guia-rápido-do-convite-ao-token)** (o processo inteiro, na ordem) e depois pela **[00 — Referência técnica comum](00-referencia-comum.md)**: endereços, cookies, CSRF, CORS, formato de erro, limites, OIDC (PKCE, armazenamento de tokens) e leitura do token. Cada fluxo repete o que é dele e aponta para lá o que é comum.

Os fronts que usam estes fluxos:

| Front | Endereço | Cliente OIDC | O que faz |
|---|---|---|---|
| Front de login | `login.tarsys.com.br` | — (usa a API de autenticação no mesmo host) | Tela de login, código do e-mail, primeiro acesso, troca e redefinição de senha |
| Área "Minha empresa" | `login.tarsys.com.br` (mesmo front) | `conta-web` | Gestão de acessos por Administrador e Gerente |
| Front do CRM | a definir | `crm-web` | Entra pelo login único |
| Front do Bot | a definir | `bot-web` | Entra pelo login único |
| Painel do staff | a definir | `backoffice-web` | Cadastro interno da Tarsys |

## Guia rápido: do convite ao token

Endereço da API: produção `https://login.tarsys.com.br`; homologação `https://backoffice-server-vd01.onrender.com` ([00 §1](00-referencia-comum.md#1-endereços)). Nos exemplos, `<api>` é esse endereço. Todas as chamadas a `/api/v1/autenticacao/*` vão com `credentials: "include"` (cookies) e, se forem `POST`, com o header `X-CSRF-TOKEN`.

### A. Primeiro acesso (uma vez por pessoa)

| # | Quem | Chamada | Resultado |
|---|---|---|---|
| A1 | Staff (painel) ou Administrador/Gerente (área "Minha empresa") | Staff: `POST <api>/api/v1/empresas/{empresaId}/acessos` ([13](13-staff-acessos.md)); cliente: `POST <api>/api/v1/acessos` ([09](09-minha-empresa-gestao-de-acessos.md)); com nome, usuário, **e-mail**, cargo, unidades e produtos | `201 { "id": "...", "situacao": "Pendente" }`; o convite entra na fila de e-mail. Sem e-mail: gerar senha provisória ([05](05-senha-provisoria-e-troca-obrigatoria.md)) e pular para B |
| A2 | Backoffice | e-mail com o link `Login:UrlAtivar?token=<token>` (produção: `https://login.tarsys.com.br/ativar?token=...`) | Link de uso único, vale 72 h |
| A3 | Front de login (`/ativar`) | `GET <api>/api/v1/autenticacao/sessao` | `200 { ..., "csrf": "CfDJ8..." }` + cookie `tarsys.csrf` |
| A4 | Front de login | `POST <api>/api/v1/autenticacao/convite` `{ "token": "<da URL>" }` | `200 { "nome", "usuario", "codigoEmpresa", "regrasSenha": { "tamanhoMinimo": 8, "tamanhoMaximo": 128 }, "validaAte" }` |
| A5 | Front de login | `POST <api>/api/v1/autenticacao/ativar` `{ "token": "<da URL>", "novaSenha": "..." }` | `204`. Não abre sessão: a pessoa entra pelo B ([04](04-primeiro-acesso-por-convite.md)) |

### B. Entrar num produto (toda vez que não houver token)

| # | Quem | Chamada | Resultado |
|---|---|---|---|
| B1 | Front do produto | Gera PKCE, `state`, `nonce` e redireciona o navegador para `GET <api>/connect/authorize?client_id=crm-web&response_type=code&scope=openid%20crm%20offline_access&redirect_uri=...&code_challenge=...&code_challenge_method=S256&state=...&nonce=...` ([01](01-entrar-num-produto-oidc.md)) | Sem sessão: `302` para `Login:UrlFront?retorno=<authorize>` (produção: `https://login.tarsys.com.br/entrar?retorno=...`). Com sessão: pula para B6 |
| B2 | Front de login (`/entrar`) | `GET <api>/api/v1/autenticacao/sessao` | `csrf`; se já houver sessão completa (`autenticado: true`), navegar direto para o `retorno` |
| B3 | Front de login | `POST <api>/api/v1/autenticacao/entrar` `{ "codigoEmpresa": "EXEMPLO", "usuario": "joana", "senha": "..." }` ([02](02-login-codigo-empresa-usuario-senha.md)) | `200 { "etapa": "Concluido" \| "CodigoEmail" \| "TrocarSenha", "emailMascarado", "reenvioEmSegundos" }` + cookie `tarsys.sessao` |
| B4 | Front de login, se `CodigoEmail` | `POST <api>/api/v1/autenticacao/codigo` `{ "codigo": "048392" }` ([03](03-codigo-por-email-2fa.md)) | `200 { "etapa": "Concluido" \| "TrocarSenha" }` |
| B5 | Front de login, se `TrocarSenha` | `POST <api>/api/v1/autenticacao/trocar-senha` `{ "novaSenha": "..." }` ([05](05-senha-provisoria-e-troca-obrigatoria.md)) | `200 { "etapa": "Concluido" }` |
| B6 | Front de login | Navega o navegador para o `retorno` (`/connect/authorize?...`). Sem `retorno`: estado `entrou` ([02](02-login-codigo-empresa-usuario-senha.md#sem-retorno-a-página-você-entrou)) | `302` para `redirect_uri?code=...&state=...` (ou `?error=access_denied`) |
| B7 | Front do produto (`/callback`) | Confere `state`; `POST <api>/connect/token` (form) `grant_type=authorization_code&client_id=crm-web&code=...&redirect_uri=...&code_verifier=...` | `200 { "access_token", "token_type": "Bearer", "expires_in": 600, "refresh_token", "id_token", "scope" }`; conferir `nonce` |
| B8 | Front do produto | Chama a API do produto com `Authorization: Bearer <access_token>` | — |

### C. Enquanto usa e ao sair

| # | Chamada | Quando |
|---|---|---|
| C1 | `POST <api>/connect/token` `grant_type=refresh_token&client_id=...&refresh_token=...` | Só se houve atividade, ~60 s antes de vencer ou num 401 da API do produto; troca os **dois** tokens ([07](07-renovacao-do-token-e-sessao.md)) |
| C2 | Navegador para `GET <api>/connect/logout?id_token_hint=...&post_logout_redirect_uri=...&client_id=...` | Botão **Sair** do produto: encerra a sessão em todos os produtos ([08](08-sair.md)) |
| C3 | `POST <api>/api/v1/autenticacao/sair` | **Sair** / **Entrar com outro usuário** dentro do front de login ([08](08-sair.md)) |
| C4 | `POST <api>/api/v1/autenticacao/esqueci-senha` `{ "codigoEmpresa", "usuario" }` → e-mail com `Login:UrlRedefinirSenha?token=...` → `GET /sessao` → `POST /redefinir-senha` `{ "token", "novaSenha" }` | Esqueci a senha (só quem tem e-mail confirmado) ([06](06-esqueci-a-senha-e-redefinicao.md)) |

### O que fazer em cada etapa ou erro

| Situação | Resposta | O que o front faz | Detalhe |
|---|---|---|---|
| Qualquer `POST` de autenticação sem CSRF válido | 400 `VALIDACAO` com `errors.csrf` | `GET /sessao` de novo e repetir **uma** vez | [00 §3](00-referencia-comum.md#3-csrf-antiforgery) |
| Convite vencido, usado ou substituído | 410 `LINK_INVALIDO` | "Peça um novo convite a quem criou o seu acesso" | [04](04-primeiro-acesso-por-convite.md) |
| Senha fora das regras (ativar, trocar, redefinir) | 400 `VALIDACAO` com `errors.novaSenha` | Mensagem no campo | [04](04-primeiro-acesso-por-convite.md) |
| Login recusado (qualquer motivo, inclusive bloqueio ou empresa desativada) | 401 `CREDENCIAIS_INVALIDAS` | Mensagem genérica; nunca dizer qual campo | [02](02-login-codigo-empresa-usuario-senha.md) |
| E-mail do código não saiu | 422 `ENVIO_EMAIL_FALHOU` | "Tente de novo em instantes" | [02](02-login-codigo-empresa-usuario-senha.md), [03](03-codigo-por-email-2fa.md) |
| Código do e-mail errado ou vencido | 401 `CODIGO_INVALIDO` | Limpar o campo; depois da 5ª, `NAO_AUTORIZADO` → voltar ao login | [03](03-codigo-por-email-2fa.md) |
| Sessão do login vencida no meio das etapas | 401 `NAO_AUTORIZADO` | Voltar para `/entrar` (mantendo o `retorno`) | [03](03-codigo-por-email-2fa.md), [05](05-senha-provisoria-e-troca-obrigatoria.md) |
| Muitas tentativas | 429 `MUITAS_TENTATIVAS` + `Retry-After` | Contagem regressiva | [00 §6](00-referencia-comum.md#6-limite-de-tentativas-429) |
| Produto não liberado, licença cancelada, cargo sem o cliente | `?error=access_denied` no callback | Mensagem + **Sair**; não reiniciar sozinho | [01](01-entrar-num-produto-oidc.md) |
| Código de autorização vencido ou `code_verifier` errado | 400 `invalid_grant` no `/connect/token` | Reiniciar o B1 sem mensagem | [01](01-entrar-num-produto-oidc.md) |
| Renovação recusada (ocioso, turno, revogado, logout, reuso) | 400 `invalid_grant` | Apagar tokens, "Sua sessão foi encerrada", voltar ao B1 | [07](07-renovacao-do-token-e-sessao.md) |
| API do produto recusou o token | 401 | Tentar **uma** renovação (C1); se falhar, como acima | [07](07-renovacao-do-token-e-sessao.md) |

Para testar estes passos na homologação sem front (Scalar ou PowerShell): [homologacao-render.md, seção 6](../processo/homologacao-render.md#6-testar-o-login-sem-front).

## Como ler cada fluxo

Todo arquivo tem as mesmas seções: **Quando acontece**, **Diagrama** (mermaid), **Estados da tela**, **Passo a passo**, **Endpoints** (método, URL, headers, schema de pedido e resposta campo a campo), **Erros e o que a tela faz**, **Sessão e tempos**, e **Situação**.

A situação de cada ponto vem marcada:
- **[Definido]**: decidido e já no contrato ([`docs/contratos/`](../contratos/README.md)) ou na visão.
- **[Proposta]**: proposta do back, aceita até ser contestada. Pode mudar na spec da feature indicada.
- **[Spec NNN]**: o detalhe é fechado na spec dessa feature, e o arquivo é atualizado nela.

## Índice

| # | Fluxo | Feature | Situação |
|---|---|---|---|
| 00 | [Referência técnica comum](00-referencia-comum.md) | 001, 003 | Definido e implementado (001, 003) |
| 01 | [Entrar num produto (OIDC + PKCE)](01-entrar-num-produto-oidc.md) | 003 | Definido e implementado na 003 |
| 02 | [Login com código da empresa, usuário e senha](02-login-codigo-empresa-usuario-senha.md) | 003 | Definido e implementado na 003 |
| 03 | [Código por e-mail (2FA)](03-codigo-por-email-2fa.md) | 003 | Definido e implementado na 003 |
| 04 | [Primeiro acesso por convite](04-primeiro-acesso-por-convite.md) | 003 | Definido e implementado na 003; reenvio pela "Minha empresa" implementado na 005 |
| 05 | [Senha provisória e troca obrigatória](05-senha-provisoria-e-troca-obrigatoria.md) | 003 | Definido e implementado na 003 (geração pelo staff); geração pela "Minha empresa" implementada na 005 |
| 06 | [Esqueci a senha e redefinição](06-esqueci-a-senha-e-redefinicao.md) | 003 | Definido e implementado na 003 |
| 07 | [Renovação do token e tempos de sessão](07-renovacao-do-token-e-sessao.md) | 003, 004 | Definido e implementado; revogação pelos produtos na 004 |
| 08 | [Sair](08-sair.md) | 003 | Definido e implementado na 003 |
| 09 | [Minha empresa: gestão de acessos](09-minha-empresa-gestao-de-acessos.md) | 005, 007, 008 | Definido e implementado na 005; `vagasTotal` e limite de usuários na 007; aviso de fatura vencida na 008 |
| 10 | [Staff: empresas clientes](10-staff-empresas.md) | 002, 004, 007 | Criar, editar, consultar, desativar e reativar implementados; atalhos para módulos e parâmetros (007) |
| 11 | [Staff: unidades da empresa](11-staff-unidades.md) | 002, 007 | Incluir, renomear, desativar e reativar implementados; `MaxUnidades` (007) |
| 12 | [Staff: licenças das empresas](12-staff-licencas.md) | 002, 004, 007, 008 | Registrar, editar, mudar situação e reenviar provisionamento implementados; plano do catálogo e sobrescrita de limites (007); ativação paga, ciclo, isenção e motivo da suspensão (008) |
| 13 | [Staff: acessos das empresas](13-staff-acessos.md) | 003, 004, 007 | Definir administrador, criar, editar, desativar, reativar, senha provisória, reenviar convite; `AcessoRevogado` aos produtos (004) |
| 14 | [Staff: entregas com falha](14-staff-entregas-com-falha.md) | 004 | Listar e reenviar (um e por destino) implementados |
| 15 | [Modo suporte do staff](15-modo-suporte-staff.md) | 006 | Abrir, listar, consultar e encerrar sessão de suporte; entrar no CRM ou no Bot do cliente com `suporte_sessao_id` e `act` |
| 16 | [Staff: planos e módulos](16-staff-planos-e-modulos.md) | 007, 008 | Catálogo de planos (criar, editar, arquivar, reativar), módulos do produto e exceções de módulo na empresa implementados |
| 17 | [Staff: parâmetros dos produtos](17-staff-parametros.md) | 007 | Definições, valores no plano e na empresa e valor resolvido com a origem implementados |
| 18 | [Staff: preços, extras e mensalidade](18-staff-precos-e-extras.md) | 008 | Preço do plano, catálogo de extras, prévia da mensalidade e iniciar cobrança implementados |
| 19 | [Staff: faturas, baixa e isenção](19-staff-faturas.md) | 008 | Lista e detalhe das faturas, baixa manual, prorrogação, cancelamento e isenção; processo diário de cobrança |
| 20 | [Minha empresa: faturas e Pix](20-minha-empresa-faturas.md) | 008 | Faturas da empresa e pagamento com Pix pelo Mercado Pago (Administrador, escopo `backoffice.financeiro`) |
| 21 | [Staff: credenciais de integração](21-staff-credenciais-integracao.md) | 009 | Criar (segredo mostrado uma vez), listar, trocar o segredo e revogar a credencial `client_credentials` de uma empresa para um produto |
| 22 | [Staff: consulta de auditoria](22-staff-auditoria.md) | 009 | Lista paginada com filtros (empresa, entidade, quem, período) e detalhe com antes e depois; registros antigos têm a empresa de quem fez |

Ainda sem arquivo: telas do staff de cadastro (002). Entram quando a spec for escrita.

## Regras que valem para todos os fluxos

- **Base:** a API de autenticação fica em `https://login.tarsys.com.br/api/v1/autenticacao/...` e o OIDC em `https://login.tarsys.com.br/connect/...`. No mesmo host, sem CORS. Em desenvolvimento, `https://localhost:5001`; na homologação, ver [00 §1 e §2.2](00-referencia-comum.md).
- **Sessão do login:** cookie httpOnly, Secure, `SameSite=Lax`, gravado pelo Backoffice. O front nunca lê nem guarda esse cookie: só chama a API com `credentials: "include"`.
- **CSRF:** os `POST` da API de autenticação exigem o token antiforgery **[Definido na 003]**: o front pega o token em `GET /api/v1/autenticacao/sessao` (campo `csrf`) e manda no header `X-CSRF-TOKEN`. O mesmo token serve para a tela inteira ([00 §3](00-referencia-comum.md#3-csrf-antiforgery)).
- **Erros:** ProblemDetails com `code` estável. A tela trata pelo `code`, nunca pelo texto de `title` ou `detail`. Catálogo: [`docs/contratos/erros.md`](../contratos/erros.md). Mostre o `correlationId` em erro 500 ("informe este código ao suporte").
- **Tokens dos produtos:** o access token vale 10 minutos e é validado pelo produto. O front guarda o access token **em memória** e o refresh token como o cliente OIDC recomendar ([00 §7](00-referencia-comum.md#7-oidc-nos-fronts-dos-produtos)). O que o token traz: [`docs/contratos/token.md`](../contratos/token.md).
- **Nunca** guardar senha, código do e-mail ou link de uso único em `localStorage`, log ou analytics.
