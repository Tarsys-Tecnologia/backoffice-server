# Códigos de erro do Backoffice

O formato do ProblemDetails (RFC 9457, com `code` estável e `correlationId` sempre presente) e os códigos comuns são os do CRM ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md)): [`crm-server/docs/contratos/erros.md`](<../../../../Tarsys CRM/crm-server/docs/contratos/erros.md>). O `code` só muda com versão nova da API (Art. VII).

## Códigos comuns usados pelo Backoffice

Definidos no CRM; aqui só o que muda de sentido no Backoffice.

| `code` | HTTP | No Backoffice |
|---|---|---|
| `VALIDACAO` | 400 | Igual ao CRM |
| `NAO_AUTORIZADO` | 401 | Sem token, token inválido ou expirado. **Não** é usado na tela de login: lá vale `CREDENCIAIS_INVALIDAS` |
| `PROIBIDO` | 403 | Cargo sem permissão para a ação (ex.: Colaborador na área "Minha empresa") |
| `NAO_ENCONTRADO` | 404 | Recurso não existe **ou pertence a outra empresa**, inclusive acesso fora das unidades do Gerente (Art. II) |
| `CONFLITO` | 409 | Concorrência otimista ou estado incompatível (ex.: reativar acesso ativo) |
| `LIMITE_LICENCA_ATINGIDO` | 422 | `MaxUsuarios` ao liberar um produto para um acesso, ou `MaxUnidades` ao criar unidade |
| `REGRA_NEGOCIO` | 422 | Outra regra de domínio violada. O `detail` explica |
| `ERRO_INTERNO` | 500 | Igual ao CRM |

## Códigos novos do Backoffice

| `code` | HTTP | Quando |
|---|---|---|
| `CREDENCIAIS_INVALIDAS` | 401 | Login recusado por **qualquer** motivo: empresa ou usuário inexistente, senha errada, acesso desativado ou bloqueado. Mesma resposta e mesmo tempo em todos os casos (Art. XI) |
| `CODIGO_INVALIDO` | 401 | Código do 2FA errado ou vencido |
| `MUITAS_TENTATIVAS` | 429 | Limite por IP nos endpoints de autenticação, ou reenvio de código antes de 60 s. Vem com header `Retry-After` |
| `LINK_INVALIDO` | 410 | Convite ou link de redefinição vencido ou já usado |
| `CODIGO_EMPRESA_DUPLICADO` | 409 | Código da empresa já existe |
| `USUARIO_DUPLICADO` | 409 | Nome de usuário já existe na empresa |
| `CARGO_NAO_PERMITIDO` | 403 | Gerente tentando criar gerente ou dar uma unidade que não tem; rebaixar ou desativar o último administrador ativo |
| `PARAMETRO_FORA_DA_FAIXA` | 422 | Valor de parâmetro fora do mínimo e máximo da definição |
| `ENVIO_EMAIL_FALHOU` | 422 | O servidor de e-mail recusou ou não respondeu ao enviar o código do 2FA (`entrar`, `codigo/reenviar`). O código vai na hora, sem fila; os outros e-mails (convite, redefinição, avisos) vão pela fila e não geram este erro |

Regras que valem para a tela de login:
- **"Esqueci a senha" responde sempre 202**, exista ou não o acesso, e em tempo mínimo fixo (300 ms) para o tempo não denunciar. Não há código de erro para "usuário não encontrado".
- O bloqueio temporário por tentativas continua respondendo `CREDENCIAIS_INVALIDAS`, nunca um código próprio.
- `MUITAS_TENTATIVAS` vem do limite por IP, não do bloqueio da pessoa, para não revelar que o usuário existe.

## Erros dos endpoints OIDC

`/connect/*` seguem o formato do OAuth 2.0 / OpenID Connect (`error`, `error_description`), **não** ProblemDetails. Os combinados com os fronts e com os servidores do CRM e do Bot:

| `error` | Onde | Quando |
|---|---|---|
| `access_denied` | Retorno do `/connect/authorize` | O acesso não tem o produto liberado, ou a licença do produto está `Cancelada`, ou o cargo não pode usar o cliente (ex.: Colaborador em `conta-web`) |
| `invalid_grant` | `/connect/token` | Refresh token vencido, revogado ou reusado (o reuso revoga a família) |
| `invalid_client` | `/connect/token` | Client credentials (`crm-api`, `bot-api`) com segredo errado |
| `invalid_request` | `/connect/token` | Client credentials pedindo escopo não liberado para o cliente (o OpenIddict usa este, não `invalid_scope`) |

Para incluir um código novo: acrescente a linha aqui no mesmo PR e avise o CRM e o Bot se o front deles puder recebê-lo.
