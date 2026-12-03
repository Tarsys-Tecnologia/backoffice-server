# Aviso aos repositórios do CRM e do Bot (login único, spec 003)

Texto para levar ao `crm-server`, ao `crm-web` e aos repositórios do Bot, **com o OK do Lucas** (nada foi enviado a outros repositórios). O contrato completo está em [`docs/contratos/token.md`](../../docs/contratos/token.md) e os erros em [`docs/contratos/erros.md`](../../docs/contratos/erros.md).

## O que mudou

O Backoffice passou a emitir o login de todos os produtos (`https://login.tarsys.com.br`, em homologação o endereço do Render). Os produtos deixam de ter tela de login própria e passam a validar o token do Backoffice.

## Para o servidor (`crm-server`, servidor do Bot)

1. **Validar o access token só com o JWKS** (`/.well-known/jwks`): assinatura RS256, `iss` igual ao emissor configurado, `aud` igual ao produto (`CRM` ou `TARSYSBOT`) e `exp`. Falha → 401 `NAO_AUTORIZADO`. Buscar o JWKS de novo ao ver um `kid` desconhecido (o Backoffice pode ter duas chaves durante uma troca).
2. **Claims usadas:** `sub` = `AcessoId` (o usuário no produto), `tenant_id` = `EmpresaId` (o `TenantId`), `cargo`, `unidades` (lista de ids ou `"*"`), `name`, `preferred_username`, `amr`. O tenant vem só da claim, nunca de header, rota ou corpo.
3. **Token curto:** validade de 10 min (parâmetro `auth.tokenAcesso.minutos`, 5 a 15). Desativação, troca de senha, logout e fim de sessão revogam o refresh token; o access token já emitido vale até vencer. O evento `AcessoRevogado` (spec 004) fecha essa janela.
4. **Token de serviço** (`crm-api`, `bot-api`): `POST /connect/token` com `grant_type=client_credentials`, `client_id`, `client_secret` e `scope=backoffice.configuracao` (opcional). Volta só access token (sem refresh), `aud = BACKOFFICE`, `sub` = id do cliente, sem `tenant_id` nem claims de pessoa, 10 min. Pedir outro quando vencer. Segredo errado → `invalid_client`; escopo não liberado → `invalid_request`. O segredo de cada cliente é configuração do Backoffice (`Oidc__Clientes__crm-api__Segredo`) e do produto, nunca do repositório.

## Para o front (`crm-web`, front do Bot)

1. **Entrar:** Authorization Code + PKCE (S256) como cliente público (`crm-web`, `bot-web`), escopos `openid crm offline_access` / `openid bot offline_access`. Os endereços de retorno precisam estar cadastrados no Backoffice (`Oidc__Clientes__<cliente>__RedirectUris__0`, `__PostLogoutRedirectUris__0`, `__Origens__0`). Fluxo: [`docs/front/01`](../../docs/front/01-entrar-num-produto-oidc.md).
2. **Renovar só com ação da pessoa** (clique, digitação, navegação) desde a última renovação. Renovar em segundo plano anula o tempo ocioso. O refresh token é rotativo: guarde sempre o novo; reusar um antigo revoga a família. Passado o ocioso ou o máximo do cargo, a renovação devolve `invalid_grant` → mandar para o login. Fluxo: [`docs/front/07`](../../docs/front/07-renovacao-do-token-e-sessao.md).
3. **Sair** = `/connect/logout` com `id_token_hint` e `post_logout_redirect_uri`. Encerra a sessão do login e derruba a renovação em **todos** os produtos abertos nela. Fluxo: [`docs/front/08`](../../docs/front/08-sair.md).
4. **Recusa no authorize** (produto não liberado para o acesso, licença cancelada, cargo sem permissão) volta como `error=access_denied` no endereço de retorno: mostrar a mensagem, sem tentar de novo.

## O que ainda é proposta

Evento `AcessoRevogado` e empresa desativada (spec 004), área "Minha empresa" (005), modo suporte com a claim `act` e credencial de integração por empresa (006). O formato do token só muda acrescentando claim nova, sem remover a antiga (Art. VII).
