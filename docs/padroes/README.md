# Padrões de código

O Backoffice segue os padrões do Tarsys CRM **por link, sem cópia** ([ADR-0012](../adr/0012-segue-os-padroes-do-crm.md)). [Lucas, 26/11]

| Padrão | Onde está |
|---|---|
| CQRS e controllers | [`crm-server/docs/padroes/cqrs-e-controllers.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/cqrs-e-controllers.md>) |
| Estrutura de pastas | [`crm-server/docs/padroes/estrutura-de-pastas.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/estrutura-de-pastas.md>) |
| Migrações | [`crm-server/docs/padroes/migracoes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/migracoes.md>) |
| Multi-tenancy | [`crm-server/docs/padroes/multi-tenancy.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/multi-tenancy.md>) |
| Testes | [`crm-server/docs/padroes/testes.md`](<../../../../Tarsys CRM/crm-server/docs/padroes/testes.md>) |

## O que o Backoffice faz diferente

Só o que muda em relação ao CRM (atualizado ao fim da feature 008).

- **Módulos:** dois módulos de negócio, `Identidade` e `Gestao`, mais `Comum` (auditoria e outbox), cada um com seu schema e seu contexto de banco, sem FK entre schemas ([ADR-0001](../adr/0001-monolito-modular-identidade-e-gestao.md)). As pastas de feature ficam dentro do módulo (definido na 001):

  | Projeto | Pastas |
  |---|---|
  | `src/Tarsys.Backoffice.Domain` | `Abstractions/` (Entity, Result, Error), `<Modulo>/<Agregado>/` (ex.: `Gestao/Parametros/`) |
  | `src/Tarsys.Backoffice.Application` | `Abstractions/` (CQRS e portas), `Behaviors/`, `Dispatching/`, `<Modulo>/Features/<Recurso>/<CasoDeUso>/`, `<Modulo>/<Recurso>/` (portas do módulo) |
  | `src/Tarsys.Backoffice.Infrastructure` | `Persistence/{Comum,Gestao,Identidade}/` (contexto, `Configurations/`, `Migrations/`), `Persistence/Conexao/`, `Persistence/Interceptors/`, `Outbox/`, `Email/`, `Parametros/`, `Seguranca/`, `Observabilidade/` |
  | `src/Tarsys.Backoffice.Api` | `Controllers/<Modulo>/`, `Middlewares/`, `Http/` (ResultToHttp, ProblemDetails, saúde), `Seguranca/` (esquemas de autenticação, políticas, `[AdministrativeAccess]`, `IUsuarioAtual` do request), `Workers/` (BackgroundService) |
  | `tests/` | `UnitTests`, `IntegrationTests` (`Infra/` com Postgres, Mailpit e o exemplo), `ArchitectureTests` |

- **Contexto de banco por módulo, uma transação:** os três contextos usam a mesma conexão do request; o decorator `Transacao` abre a transação e o `UnidadeDeTrabalho` grava todos no fim. Handler não chama `SaveChanges`. Auditoria (interceptor) e outbox (`ComumDbContext`) entram na mesma transação.
- **Unicidade pelo banco:** regra de "não pode repetir" (código da empresa, nome de unidade, licença vigente) tem índice único no banco. O handler ainda confere antes, para a mensagem amigável no caso comum; a corrida é resolvida pelo índice: o `UnidadeDeTrabalho` traduz a violação (Postgres `23505`) pelo **nome do índice** para um código do catálogo, registrado com `TraducaoUnicidade.Registro` na DI da Infrastructure. Índice novo que pode colidir em uso normal entra nesse registro (spec 002, research R2).
- **Concorrência otimista:** agregado editável pelo front tem `uint Versao` mapeado para a coluna de sistema `xmin` (`IsRowVersion`), exposto como `versao` (texto) nas leituras e exigido no `PUT`. O repositório aplica a versão recebida com `DefinirVersaoEsperada`; versão velha vira 409 `CONFLITO` no `UnidadeDeTrabalho` (research R4).
- **Regra que olha várias linhas do agregado** (ex.: "ao menos uma unidade ativa"): o repositório trava a raiz com `SELECT ... FOR UPDATE` ao carregar para alteração, para que duas alterações do mesmo agregado rodem em série.
- **Leitura:** queries usam uma porta de leitura no módulo (ex.: `IConsultasGestao`) com DTOs da Application; a implementação na Infrastructure projeta direto para DTO com `AsNoTracking`. Busca por texto com `ILIKE` escapa `%`, `_` e `\`.
- **Erros de validação:** `errors` usa o nome do campo como no JSON, em camelCase em cada parte (`contato.email`, `unidades[0]`).
- **O que depende de pacote do ASP.NET Core fica na API:** workers (`BackgroundService`), cifra (Data Protection), `HttpClient` tipado. A Infrastructure expõe a lógica e as portas (`ICifra`, `EntregadorWebhook`).
- **Retenção:** auditoria e registro de autenticação ficam no mínimo 6 meses, sem limpeza na 001 (FR-012b); outbox entregue é apagada depois de 30 dias (`Outbox:RetencaoEntreguesDias`).
- **Testes:** xUnit v3 no Microsoft Testing Platform (`dotnet test --solution Tarsys.Backoffice.sln`), AwesomeAssertions no lugar do FluentAssertions, cobertura com `coverlet.MTP`.
- **Tenant:** no Backoffice o tenant é a `Empresa` (`EmpresaId`), lida só da claim `tenant_id`. A API do staff é administrativa (`[AdministrativeAccess]`), sem filtro por empresa, e toda ação é auditada (Art. II).
- **Endpoints OIDC:** os controllers de `/connect/*` seguem o modelo do OpenIddict (passthrough). A regra (quem entra em qual produto, quais claims saem) fica em handlers testáveis, como em qualquer outro caso de uso (ADR-0012).
- **Fluxos para o front:** todo endpoint usado por um front tem o fluxo em [`docs/front/`](../front/README.md), no mesmo PR (Art. VII).

### Módulo Identidade (spec 003)

- **Pessoa e acesso:** `Pessoa` (nome, e-mail, senha, 2FA, bloqueio) é separada de `Acesso` (empresa, usuário, cargo, unidades, produtos). O token sai do acesso: `sub` = `AcessoId` ([ADR-0005](../adr/0005-login-por-codigo-da-empresa-e-pessoa-separada-de-acesso.md)). Senha com o hasher do Identity, sem `UserManager` ([ADR-0014](../adr/0014-hash-do-identity-sem-usermanager.md)).
- **Segredo só como hash:** código do 2FA, token de convite e de redefinição ficam no banco só como SHA-256 (`TokenUsoUnico.Hash`); o valor em claro só existe no e-mail. Nada disso vai para log, auditoria ou registro de autenticação.
- **Recusa como sucesso:** `entrar` devolve `ResultadoEntrar.Recusa` como **sucesso** do caso de uso, para a transação gravar o registro e os contadores de bloqueio; a API traduz para 401 `CREDENCIAIS_INVALIDAS`. Usuário inexistente confere a senha contra um hash fictício, para o tempo ser o mesmo.
- **Origem do request:** IP e navegador chegam aos handlers pela porta `IOrigemRequest` (implementada na API). O IP real só vem do `X-Forwarded-For` de proxy listado em `Proxy:RedesConfiaveis`.
- **Revogação:** toda derrubada de sessões passa por `IRevogacaoSessoes.RevogarAsync(acesso, exceto, motivo)`, que revoga os tokens do OpenIddict e grava `SessaoRevogada` com o motivo (`AcessoAlterado`, `AcessoDesativado`, `SenhaProvisoria`, `SenhaTrocada`, `SenhaRedefinida`).
- **Passthrough OIDC:** o OpenIddict valida o protocolo (cliente, PKCE, redirecionamento, escopo) e repassa `authorize`, `token` e `logout` ao `OidcController`, que chama handlers para a regra (`EmitirToken` no authorize e na renovação, `EmitirTokenServico` no client credentials, `EncerrarSessao` no logout) e monta a identidade com as claims de [`token.md`](../contratos/token.md). Clientes vêm de `Oidc:Clientes:<id>` e são gravados ao subir (`CadastroClientesOidc`).
- **Tela de login:** cookie de sessão de login + CSRF de duplo envio (`[ExigeCsrf]` nos POSTs de `/api/v1/autenticacao/*`). Em Staging os dois cookies são `SameSite=None` e há CORS com credenciais para o front em outra origem; fora de Staging, não ([`docs/front/00`](../front/00-referencia-comum.md) §2.2).
- **Limite por IP:** rate limiter do ASP.NET Core, global, por caminho e IP, antes da autenticação (o OpenIddict atende `/connect/token` dentro dela). Limites em `LimiteTentativas` (ver `docs/front/00` §6).
- **Chaves:** certificados de assinatura e criptografia do OIDC e o da Data Protection vêm de configuração (PFX em base64 + senha); as chaves da Data Protection ficam no banco (`comum."ChaveDataProtection"`), cifradas pelo certificado. Staging e Production não sobem sem eles; Development e Testes usam chaves efêmeras.
- **Comandos de linha:** o mesmo executável da API roda `criar-staff --nome --usuario --email` (primeiro staff, recusado se já houver staff ativo) e `gerar-certificado --nome` (PFX em base64 + senha para um secret). Rodam e saem sem subir o servidor (`Comandos.cs`).

### Contrato com os produtos (spec 004)

- **Porta entre módulos em `Application/Contratos/`:** quando a Gestao precisa de algo da Identidade (ou o contrário), a porta fica fora dos dois módulos, como a `IGestaoConsulta` da 003. Ex.: `ISessoesDaEmpresa.RevogarTodasAsync(empresaId)`, que a empresa desativada usa para derrubar as sessões de todos os acessos dela na transação do caso de uso; a implementação fica na Infrastructure (Art. III). Os nomes e produtos de evento também ficam aí (`EventosProdutos`).
- **Avisos aos produtos num ponto só:** handler da Gestao que muda algo da configuração chama `AvisosProdutos` (`ConfiguracaoAlteradaAsync`, `ConfiguracaoAlterada(empresa, produto)`, `ParametroAlteradoAsync`, `ProvisionarAsync`) **só no caminho de sucesso**, depois da regra; quem recebe cada evento está no [catálogo de eventos](../contratos/eventos/README.md#quem-emite-quando-e-para-quem-spec-004). O `AcessoRevogado` sai da `IRevogacaoSessoes` da 003, no mesmo ponto que revoga os tokens, com `revogadoEm` truncado para o segundo.
- **Auditoria explícita (`IAuditoria`):** ação que não altera entidade auditada (reenviar provisionamento, reenviar item da outbox) chama `IAuditoria.Registrar(entidade, entidadeId, acao, detalhe)`; o detalhe vira o "depois", em JSON. Ação que altera entidade continua auditada só pelo interceptor. O interceptor serializa enums como número (ex.: `Status: 1`).
- **`Controllers/Integracao/`:** API lida por serviço de produto (hoje, a configuração). Só aceita o token de serviço (`client_credentials`) com o escopo `backoffice.configuracao`, pela política `ServicoConfiguracao`; cada cliente só lê o próprio produto (`crm-api` → `CRM`, `bot-api` → `TARSYSBOT`). Não usa `[AdministrativeAccess]` nem tenant de claim: o tenant vem da rota e o produto limita o que se lê.
- **ETag de leitura para produto:** `W/"<hash>"` do conteúdo serializado (SHA-256, sem campos de relógio como `geradoEm`), igual ao campo `versao`; `If-None-Match` com comparação fraca → 304 (`VersaoConfiguracao`).
- **Administração da outbox:** a porta `IOutboxAdministracao` lista os `Falhou` sem projetar o corpo nem o conteúdo do e-mail e devolve um item a `Pendente` com o mesmo id; o worker faz o resto. Destinos de webhook só de configuração (`Outbox:Destinos:<produto>`), nunca do banco.

### Gestão de acessos pela empresa (spec 005)

- **Um caso de uso, vários atores:** os commands e queries de acessos recebem um `Solicitante` (`Solicitante.Staff` nas rotas do staff, `Solicitante.Cliente(sub)` nas da "Minha empresa"). O handler monta o `AtorAcessos` pelo `ResolvedorAtor`, que relê o acesso no banco a cada pedido (ativo, da empresa do token, Administrador ou Gerente; senão 403 `PROIBIDO`), e pergunta à `PoliticaAcessos` (pura, testada em unitário) o que ele pode. Regra nova por cargo entra na política, não em handler novo.
- **Ordem dos erros:** ator → próprio acesso (403) → fora do alcance (404, sem revelar que existe) → cargo e unidades (403) → regras da 003. O helper `RegrasAcesso.AlvoAsync` faz as três primeiras para as rotas com `{id}`.
- **Política `MinhaEmpresa`:** Bearer do OpenIddict com `aud` BACKOFFICE, `client_id` `conta-web`, escopo `backoffice.acessos` e cargo Administrador ou Gerente; 401/403 em ProblemDetails como a `ServicoConfiguracao`. O controller tira a empresa e quem pede do token (`MinhaEmpresa.QuemPede`); nenhuma rota do cliente recebe a empresa.
- **Filtro de alcance no SQL:** lista paginada (`ListarPaginaAsync`) com o filtro do Gerente (`Colaborador` com alguma unidade dele) na consulta, ordem nome + id e `total` com os mesmos filtros.

### Modo suporte do staff (spec 006)

- **Um caminho dentro do `EmitirToken`:** o `EmitirTokenCommand` ganhou `SuporteSessaoId` e `Entrada`. Sem eles, nada muda; com eles, depois das conferências da sessão de login, o handler confere cliente, staff, sessão de suporte, produto, empresa e licença e monta o token da empresa cliente. Não há command separado (duplicaria ocioso, máximo e atividade).
- **Recusa com motivo interno:** o caminho de suporte devolve `RecusaSuporte.Erro(motivo)` (`PROIBIDO`, descrição genérica, motivo em `Error.Campos`). Como o pipeline desfaz a transação do comando que falhou, o `OidcController` registra a recusa com outro comando (`RegistrarRecusaSuporteCommand`). Use o mesmo padrão sempre que uma falha precisar deixar rastro.
- **Revogação lógica:** encerrar uma sessão de suporte não revoga tokens no OpenIddict pelo `sub` (derrubaria o painel e as outras sessões do staff); a renovação cai porque cada troca confere a sessão de suporte de novo. Para os produtos, `AcessoRevogado` com `SuporteEncerrado`.
- **Prazos pelo menor:** `exp` = `min(token, fim previsto − agora)`; refresh = `min(ocioso, fim do turno, fim previsto − agora)`; id token com o limite do access token (`SetIdentityTokenLifetime`).
- **`act` como claim JSON** (`JsonClaimValueTypes.Json`), só no access token; a claim interna `suporte_sessao_id` vai com destino vazio, como a `sessao_id`.
- **Endereço de entrada por configuração:** `Suporte:UrlEntrada:<PRODUTO>` com `{id}`, validado na partida pelo `EnderecosSuporte` (Infrastructure, testável em unitário): URL absoluta, marcador presente, `https` fora de Development e Testes.

### Planos, módulos e parâmetros (spec 007)

- **Trava antes de contar vaga:** liberação de produto (criar, acrescentar, reativar acesso) chama `VagasDeUsuario.ConferirAsync`, que pega `ITravaLimites.TravarAsync` (`pg_advisory_xact_lock` por empresa e produto, em ordem ordinal das chaves) na transação do command e só então conta os acessos. Dois pedidos ao mesmo tempo: só um passa. Unidades usam o `FOR UPDATE` que o `EmpresaRepositorio.ObterAsync` já faz. Limite novo que dependa de contagem segue o mesmo padrão: travar, contar, decidir, tudo na transação.
- **Limite efetivo num ponto só:** `EfetivoDaEmpresa` (Infrastructure) calcula módulos (plano + exceções + `*.CORE`) e limites (sobrescrita por cima do plano) para a configuração, o `TenantProvisionado` e as telas do staff. Não repita a regra em consulta própria.
- **Erro de limite com campos:** `LIMITE_LICENCA_ATINGIDO` sai com `Error.Campos` (`produtos` ou `unidades`); o `Problemas` emite `errors` sempre que o erro tem campos, não só em `VALIDACAO`.
- **Expand/contract na licença:** a 007 acrescentou `PlanoId` (nulo no banco) e manteve a coluna texto `Licenca.Plano`, agora com o código do plano. O domínio sempre grava os dois. Numa feature pequena depois da 007 em produção: `PlanoId` obrigatório e a coluna texto removida (dois deploys, Art. VIII). Até lá, não leia `Licenca.Plano` para decidir nada: use o plano.
- **Evento só quando o efeito muda:** exceção de módulo e valor de parâmetro avisam (`ConfiguracaoTenantAlterada`) só as empresas cuja configuração efetiva mudou (ex.: exceção igual ao plano não avisa; valor de plano não avisa empresa com valor próprio). Editar um plano avisa todas as empresas com licença não cancelada dele, e só quando módulos ou limites mudaram (trocar o nome não avisa). Use os métodos do `AvisosProdutos` (`PlanoAlteradoAsync`, `DefinicaoAlteradaAsync`, `ValorDoPlanoAlteradoAsync`), que já fazem a conta.
- **Índice único vira 409:** `TraducaoUnicidade.Registro(indice, erro)` para cada índice único novo (`IX_ModuloEmpresa_EmpresaId_Modulo`, `IX_ParametroDefinicao_Chave`, `IX_ParametroValor_DefinicaoId_Escopo_EscopoId`), com o nome do índice numa constante da configuração do EF.

### Cobrança e gateway (spec 008)

- **Gateway atrás de uma porta, com falso nos testes:** `IGatewayPagamento` (Application) com o adaptador `GatewayMercadoPago` (Infrastructure, `HttpClient` tipado registrado na API, sem SDK) e o `GatewayPagamentoFalso` nos testes de integração, registrado pela `BackofficeFactory`. Nenhum teste chama a internet; o adaptador real é testado com `HttpMessageHandler` falso e respostas gravadas em `Exemplos/*.json`. Falha do gateway vira `GATEWAY_INDISPONIVEL` (503), nunca exceção.
- **Aviso de entrada assinado:** rota anônima em `Controllers/Integracao/`, com limite próprio por IP (`LimiteTentativas:AvisoGateway`). Confere a assinatura HMAC-SHA256 (comparação em tempo constante, janela de 10 min), **consulta a order no gateway** (o corpo do aviso nunca é a prova) e só então despacha o command. Idempotente pelo índice único do id externo. 401 sem tocar em nada; 500 quando a consulta falha, para o provedor reenviar.
- **Worker que despacha commands:** o `CobrancaWorker` não tem regra; a cada ciclo despacha as cinco etapas (`GerarFaturasDoDia`, `MarcarVencidas`, `EnviarLembretes`, `SuspenderInadimplentes`, `ConciliarCobrancas`) pelo `IDispatcher`, cada uma no próprio escopo e transação, com `Agora` no command (o teste passa a data que quer simular). Cada etapa pega `pg_try_advisory_xact_lock(hashtext('cobranca:<etapa>'))`: quem não pega pula o ciclo (`ResultadoEtapa.Pulou`). Uma etapa que falha vai para o log e não para as outras. Ligado só por configuração (`Cobranca:Ativa`).
- **Um item ruim não derruba a etapa:** antes de criar algo que um índice único recusaria no commit (ex.: fatura do mesmo ciclo), confira e pule; a violação no commit desfaz a transação da etapa inteira.
- **Dinheiro em centavos:** `long` em centavos no domínio, no banco e na API; texto em reais só nos e-mails (`Dinheiro.Reais`, pt-BR). Para o Mercado Pago, o adaptador converte para reais com duas casas.
- **Datas no fuso da empresa:** "hoje" de cada regra (vencida, suspensão, prorrogação, isenção) é `Ciclos.Hoje(agora, empresa.FusoHorario)`; a busca no banco usa uma margem sobre a data UTC e o filtro fino é por empresa.
- **Regra compartilhada num serviço da Application:** `Faturamento` reúne o que vários casos de uso fazem (ativação paga, geração do ciclo, aplicação do que o gateway diz, reativação por pagamento, e-mails) e roda dentro da transação de quem chamou.

