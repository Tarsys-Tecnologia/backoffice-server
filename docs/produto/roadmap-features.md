# Roadmap de features (Spec Kit)

Cada linha vira uma pasta `specs/NNN-nome/` via `/speckit-specify`. Este arquivo define **fronteiras e ordem** de cada feature, e o detalhe fica na spec dela. Seções citadas (§) são da [visão e arquitetura](visao-e-arquitetura.md). Regras gerais: [constituição](../../.specify/memory/constitution.md).

**Meta:** o login é a **primeira entrega de dezembro/2026** [Lucas]; o pós-venda (CRM + Bot) vai ao piloto em **janeiro/2027**. Ordem e cortes: **[Proposta]**.

| # | Feature | Entrega | Depende de | Cobre (visão) |
|---|---|---|---|---|
| 001 | `fundacao` | Dezembro | — | §3, §5, §10, §11, Art. I–XII |
| 002 | `cadastro-minimo-staff` | Dezembro | 001 | §8.1 (Empresa, Unidade, ProdutoTarsys, Licenca simples), §8.3 |
| 003 | `login-unico` | **Dezembro (entrega principal)** | 001, 002 | §7.1–§7.5, §7.7, §7.8 (autenticação e OIDC), §9.3 |
| 004 | `contrato-com-produtos` | Dezembro | 002, 003 | §7.5 (revogação), §9.1, §9.2 |
| 005 | `gestao-de-acessos-minha-empresa` | Antes do piloto (janeiro) | 003 | §7.2, §7.8 (Minha empresa), §8.4 |
| 006 | `modo-suporte-staff` | Antes do piloto (janeiro) | 003, 004 | §7.6 |
| 007 | `planos-modulos-parametros` | Feita (dezembro) | 002, 004, 005 | §8.1 (Modulo, Plano, ModuloEmpresa, Parametro*), §8.2, §8.4 |
| 008 | `cobranca-e-gateway` | Implementada (dezembro, aguarda G3) | 007 | §2 não-objetivos; modelo híbrido do Bot (pacote de entrada §6.4) |
| 009 | `auditoria-e-credenciais-integracao` | Feita (dezembro) | 001, 003 | §7.4 (integrações entre sistemas), §8.1 (Auditoria), §8.3 (consulta de auditoria, credenciais) [Lucas, 10/12] |
| 010 | `catalogo-produtos` | Feita (dezembro) | 003, 004, 007 | §8.1 (ProdutoTarsys, Modulo), §9.1 |
| 011 | `sessao-por-produto` | Feita (dezembro) | 003, 007, 010 | §7.5 (sessões), §8.3 (parâmetros) |

Previsto, sem número: self-service (cadastro e contratação pelo cliente), 2FA por aplicativo (TOTP), pessoa em várias empresas, tela para o cliente ver as sessões de suporte, parâmetro por unidade no Backoffice.

## 001 — Fundação

**Entra:**
- solution e projetos (estrutura de pastas do CRM, adaptada por módulo; o que muda fica em `docs/padroes/README.md`);
- dispatcher CQRS e decorators (log → módulo → validação → transação), Result Pattern, ProblemDetails com `code`;
- `DbContext` por módulo (`identidade`, `gestao`) e `comum` (auditoria e outbox), com testes de arquitetura da fronteira (Art. III);
- interceptor de auditoria;
- outbox e worker de entrega de webhook (assinatura HMAC do transporte do CRM, `crm-server/docs/contratos/webhooks.md`);
- `IEnvioEmail` com implementação SMTP (Gmail em desenvolvimento) e Brevo;
- catálogo de parâmetros mínimo (`ParametroDefinicao` e `ParametroValor` nos escopos Sistema e Empresa) com os `auth.*` da §7.5 em seed;
- Serilog/OpenTelemetry, base de testes com Testcontainers, CI do .NET;
- padrões e processos do CRM **por link, sem cópia** [Lucas, 26/11]: `docs/padroes/README.md` e `docs/processo/README.md` só com o que o Backoffice faz diferente (ADR-0012).

**Não entra:** login, cadastro de empresa.

**Pronto quando:** um command de exemplo passa pelo pipeline, grava auditoria e um evento na outbox, e o worker entrega o webhook assinado a um receptor de teste. Um parâmetro `auth.*` é lido com o padrão do Sistema e com sobrescrita por empresa.

## 002 — Cadastro mínimo do staff

**Entra:**
- `Empresa` (código único e imutável, fuso), `Unidade`, `ProdutoTarsys` (seed `BACKOFFICE`, `CRM`, `TARSYSBOT`), `Licenca` com status e validade (sem plano completo: plano como texto);
- empresa `TARSYS` em seed;
- API do staff para essas entidades (§8.3). O primeiro Administrador **não** entra aqui: o staff o define na 003, junto com o convite [Lucas, 01/12];
- autorização provisória do staff por chave de ambiente **só em desenvolvimento**, trocada pelo token na 003.

**Não entra:** módulos, planos, limites (`MaxUnidades`, `MaxUsuarios`: vêm com os planos na 007 [Lucas, 01/12]), parâmetros por tela, provisionamento (004).

**Pronto quando:** o staff cadastra a empresa do piloto com as lojas como unidades e licença `Trial` no CRM e no Bot; `CODIGO_EMPRESA_DUPLICADO` funciona.

## 003 — Login único

**Entra:**
- Pessoa (Identity) e Acesso com cargo, unidades e produtos liberados (§7.1, §7.2);
- API de autenticação do front de login (§7.8): entrar, código do e-mail, troca de senha, esqueci e redefinir senha, ativar convite, sair, sessão;
- 2FA por e-mail com as regras da §7.3; convite e senha provisória;
- OpenIddict: discovery, JWKS, authorize em passthrough para o front de login, token, logout, revoke; clientes `crm-web`, `bot-web`, `backoffice-web`, `conta-web`; client credentials `crm-api` e `bot-api`;
- claims da §7.4 e contrato em `docs/contratos/token.md`;
- sessões com tempo ocioso e máximo por cargo (§7.5), refresh rotativo, logout de todos os produtos da sessão;
- segurança da tela (§7.7): mensagem única, bloqueio, limite por IP, registro de autenticação, CORS do token;
- staff entrando no Backoffice (`aud = BACKOFFICE`), substituindo a chave provisória da 002;
- "definir administrador da empresa" no cadastro do staff: cria o acesso Administrador e manda o convite (saiu da 002) [Lucas, 01/12];
- chaves de assinatura e Data Protection persistidas.

**Não entra:** gestão de acessos pelo cliente (005), modo suporte (006), eventos para os produtos (004).

**Pronto quando:** um Colaborador do piloto entra pelo front de login com código da empresa + usuário + senha e recebe um token válido para o CRM que um teste valida só com o JWKS; um Administrador passa pelo código do e-mail; um acesso desativado recebe `CREDENCIAIS_INVALIDAS`; o tempo ocioso derruba a sessão conforme o parâmetro.

## 004 — Contrato com os produtos

**Entra:**
- `GET /api/v1/tenants/{tenantId}/configuracao?produto=` com ETag e o schema `docs/contratos/configuracao.v1.schema.json` (§9.1);
- provisionamento por produto e `TenantProvisionado` v2 (v1 marcada como descontinuada);
- `ConfiguracaoTenantAlterada` em toda mudança de empresa, unidade, licença ou parâmetro;
- `AcessoRevogado` v1 e revogação dos refresh tokens em desativação e alteração de acesso (§7.5);
- empresa desativada e licença cancelada (§7.5);
- `DestinoWebhook` por produto;
- reenvio manual de eventos e e-mails `Falhou` por endpoint do staff (decidido na clarify da 001);
- testes de contrato dos três eventos e da configuração.

**Pronto quando:** um receptor de teste no formato do CRM recebe `TenantProvisionado` v2, lê a configuração, recebe `AcessoRevogado` ao desativar um acesso, e um token emitido antes de `revogadoEm` é recusado pela regra da §7.5.

## 005 — Gestão de acessos ("Minha empresa")

**Entra:** API de acessos para Administrador e Gerente (§7.8), com regras de cargo (§7.2), limite `MaxUsuarios` ao liberar produto (§8.4) — aplicado só quando o plano definir o limite; até a 007 não há limite [Proposta, consequência da decisão de 01/12], filtro por empresa e testes de isolamento (Art. II), inclusive do Gerente fora das unidades dele.

**Pronto quando:** o Administrador do piloto cria um Gerente; o Gerente cria um Colaborador sem e-mail com senha provisória e o desativa; o Gerente recebe `CARGO_NAO_PERMITIDO` ao tentar criar outro Gerente.

## 006 — Modo suporte do staff

**Entra:** sessão de suporte com motivo e prazo, parâmetro `suporte_sessao_id` no authorize, token com `act`, registro das sessões (§7.6).

**Pronto quando:** o staff abre uma sessão de suporte no Bot do piloto, recebe um token com `tenant_id` do cliente e `act` com a identidade dele, e a sessão expira no prazo.

## 007 — Planos, módulos e parâmetros

**Entrou:** catálogo de planos por produto (módulos, limites fixos, valores de parâmetro), licença com plano do catálogo e sobrescrita de limites, `MaxUsuarios` e `MaxUnidades` aplicados com trava, exceções de módulo por empresa, definições e valores de parâmetro pelo staff, configuração e `TenantProvisionado` com módulos e limites efetivos; planos legados para as licenças antigas [Lucas, 07/12, Q1–Q7]. Detalhe: [spec](../../specs/007-planos-modulos-parametros/spec.md).

**Ficou para depois:**
- **Contract da licença** (feature pequena, depois da 007 em produção): `Licenca.PlanoId` obrigatório e a coluna texto `Licenca.Plano` removida (Art. VIII, dois deploys).
- Módulo novo continua sendo migração (catálogo fixo, Q7); parâmetro por unidade no Backoffice continua previsto.
- No CRM e no Bot: tratar `modulos` como lista real, aplicar `MaxInstancias` e `MaxMensagensMes`, ler os parâmetros `crm.*` e `bot.*` ([contratos](../contratos/README.md#pendências-nos-outros-repositórios)).

## 008 — Cobrança e gateway

**Entrou:** preço mensal do plano e catálogo de extras por produto (limite acima do plano e módulo por exceção), prévia da mensalidade, fatura mensal congelada por licença com primeira fatura na ativação paga, Pix pelo Mercado Pago (API de Orders, sem SDK) com aviso assinado e conciliação diária, processo diário (gerar, vencer, lembrar, suspender por inadimplência, reativar ao pagar), ações do staff (baixa manual, prorrogar, cancelar, isenção, iniciar cobrança de licença antiga), faturas e Pix na "Minha empresa" (Administrador, escopo `backoffice.financeiro`) e aviso de fatura vencida em `GET /empresa`. Detalhe: [spec](../../specs/008-cobranca-e-gateway/spec.md); telas [18](../front/18-staff-precos-e-extras.md), [19](../front/19-staff-faturas.md), [20](../front/20-minha-empresa-faturas.md).

**Ficou fora:** nota fiscal; cartão recorrente; cobrança por excedente de envios medido pelo Bot; multa e juros; cupons e descontos; self-service de contratação; pró-rata na troca de plano (vale na próxima fatura, Q5); geração manual de fatura para um ciclo cancelado.

**Depende do Lucas para ligar:** conta e credenciais do Mercado Pago, webhook registrado no painel e `Cobranca__Ativa=true` ([homologação §3.3](../processo/homologacao-render.md)).

## 009 — Consulta de auditoria e credenciais de integração [Lucas, 10/12]

**Entra:**
- **Consulta de auditoria pelo staff** (§8.3): lista paginada de `comum.Auditoria` com filtros por entidade (tipo e id), período, quem fez (acesso, e `act` na sessão de suporte) e empresa; detalhe com o antes e o depois. Só leitura, só staff.
- **Credenciais de integração por empresa e produto** (§7.4): o staff cria uma credencial `client_credentials` para uma empresa e um produto, com escopo (ex.: `bot.integracao`); o segredo aparece **uma vez**; listar, revogar e trocar o segredo. O token leva `tenant_id` da empresa dona e `aud` do produto chamado ([token.md](../contratos/token.md)). Credencial revogada ou empresa desativada → `invalid_client`.

**Não entra:** tela do cliente para ver a auditoria ou as sessões de suporte; credencial criada pelo próprio cliente; exportação da auditoria.

**Pronto quando:** o staff cria a credencial do CRM do piloto para chamar o Bot, recebe o segredo uma vez, troca-o por um token com `tenant_id` do piloto e `aud = TARSYSBOT`; depois de revogar, a troca é recusada. A consulta de auditoria mostra a criação e a revogação da credencial, filtrada pela empresa e pelo staff que fez.

**Como foi feito (dezembro):**

**Entrou:** a auditoria passou a gravar a **empresa afetada** (`GET /api/v1/auditoria` e `/{id}`, só staff, [contrato](../contratos/auditoria-api.openapi.yaml), tela [22](../front/22-staff-auditoria.md)); o agregado `CredencialIntegracao` e a API do staff em `api/v1/empresas/{empresaId}/credenciais-integracao` (criar, listar, trocar o segredo, revogar; segredo só na resposta, `Cache-Control: no-store`; [contrato](../contratos/credenciais-integracao-api.openapi.yaml), tela [21](../front/21-staff-credenciais-integracao.md)); o token `client_credentials` com `tenant_id`, `aud` do produto e escopo `<produto>.integracao` ([token.md](../contratos/token.md)); recusa `invalid_client` para credencial revogada, segredo antigo e empresa desativada. Teste ponta a ponta: `ProntoQuandoIntegracaoTests`.

**Ficou fora:** tela do cliente para a auditoria e as sessões de suporte; credencial criada pelo próprio cliente; exportação da auditoria; reescrever a empresa dos registros anteriores à 009 (neles é a de quem fez a ação); validade do segredo.

**Pronto quando, como entregue:** o teste usa o `CRM` como produto chamado (`aud = CRM`, escopo `crm.integracao`), porque o produto é qualquer licenciável do catálogo; o escopo é sempre o código do produto em minúsculas, então para o Bot seria `aud = TARSYSBOT` e `tarsysbot.integracao` (e não `bot.integracao`, como o texto original previa). A auditoria mostra `Criado` e `Revogado` da credencial pela empresa e pelo staff, sem o segredo em lista nem detalhe.

## 010 — Catálogo de produtos dinâmico

**Por quê:** produto e módulo eram lista fixa em código e em migração: lançar o Tarsys Agro exigiria mudar e publicar o Backoffice. Agora o catálogo é cadastro do staff.

**Entra:**
- API do staff para cadastrar produto (`POST /api/v1/produtos`) e módulo (`POST /api/v1/produtos/{produto}/modulos`), com a Gestão e a Identidade lendo o catálogo no lugar de listas fixas ([contrato](../contratos/produtos-api.openapi.yaml)).
- Cada cliente OIDC declara o produto na configuração (`Oidc:Clientes:<id>:Produto`); a audiência do token (`aud`) é o código do produto.
- Escopos dos clientes configurados passam a ser registrados no servidor OIDC.

**Pronto quando:** um produto novo (o teste usa `AGRO`) é cadastrado só pela API e pela configuração: o login do front dele devolve token com `aud = AGRO` e o refresh funciona, o staff abre sessão de suporte, e o serviço do produto lê a configuração da empresa com os módulos do plano. Nenhuma linha de código de produção cita o produto.

## 011 — Sessão e token por produto [Lucas, 21/12]

**Por quê:** hoje o tempo do token e da sessão é só **por cargo** (§7.5): colaborador com no máximo 12 h e 2 h ocioso, privilegiado com 12 h e 30 min. Isso serve a loja e escritório, mas não a um produto de campo. O **Tarsys Agro** precisa de pessoas que ficam cerca de **1 dia sem sinal** no retiro. A regra certa vale para qualquer produto: **a expiração do token e da sessão é definida por produto**, e não só por cargo. [Lucas, 21/12]

**Entra:**
- ~~Os parâmetros de sessão da §7.5 passam a ter valor **por produto**: `auth.tokenAcesso.minutos`, `auth.sessao.*.maximoHoras` e `auth.sessao.*.ociosoMinutos`. Continuam com padrão no Sistema, e o produto sobrescreve.~~ *Substituído pelo desenho: perfil no produto (não parâmetros `auth.*` por produto).* A validade aplicada é a do produto do token (`aud`) e do cargo do acesso.
- O máximo e o ocioso continuam por cargo **dentro** de cada produto, porque o colaborador e o privilegiado seguem diferentes.
- ~~As faixas (mín–máx) passam a ser por produto, para que um produto de campo aceite sessões de dias sem abrir isso para o CRM.~~ *Substituído: teto técnico único (7 dias de ocioso, 30 de máximo).*
- ~~A regra "renovar só com ação da pessoa" (§7.5) passa a ser configurável por produto.~~ *Substituído: a regra de atividade fica só no contrato dos fronts.* Um app com fila offline precisa renovar ao sincronizar.
- Sessão em `login.tarsys.com.br` aberta para vários produtos: cada refresh token segue a validade do seu produto.
- Contrato: atualizar `docs/contratos/token.md` (validade por produto) e o fluxo 07 do front.

**Decidido [Lucas, 21/12]:**
- Agro: ocioso de até **7 dias**.
- Só a equipe Tarsys (staff) define os tempos de sessão. A empresa não sobrescreve.

**Decisão de implementação:** o perfil fica no próprio produto (`PUT /api/v1/produtos/{codigo}/sessao`), não num escopo novo de parâmetro nem no plano. Campo vazio herda o parâmetro da empresa ou do Sistema; tetos de 7 dias (ocioso) e 30 dias (máximo).

**Não entra:** credencial de aparelho ou PIN offline. Isso fica no produto: o Agro emite a própria credencial do aparelho até esta feature existir, e depois pode rever.

**Pronto quando:** com o mesmo login, um colaborador recebe uma sessão de 12 h no CRM e uma sessão com o ocioso configurado para o Agro (ex.: 7 dias). Um teste confirma que cada refresh token vence na validade do seu produto. O CRM e o Bot continuam com os valores de hoje sem nenhuma configuração nova.

## Fora deste repositório (front, outro projeto) [Lucas]

- Dezembro: tela de login em `login.tarsys.com.br` (código da empresa, usuário, senha, código do e-mail, primeiro acesso, troca e redefinição de senha) e tela interna simples de cadastro para o staff.
- Até janeiro: área "Minha empresa" (gestão de acessos). **[Proposta]**
- Regra de integração dos fronts: renovar o token só com atividade da pessoa (§7.5).

## Impacto nos outros repositórios (a abrir lá)

- **CRM:** ADR nova substituindo a ADR-0007 (login único); revisão da visão §6.1, §7.1, §7.3 e §8.2; feature 001 do CRM sem Identity próprio e sem token de serviço por chave; `TenantProvisionado` v2 e `AcessoRevogado` v1 em `docs/contratos/eventos/`.
- **TarsysBot:** feature 001 com usuários e staff vindos do token; mesmos contratos novos.
