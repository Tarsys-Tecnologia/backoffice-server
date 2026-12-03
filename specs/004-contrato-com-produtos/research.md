# Research: Contrato com os produtos

Decisões técnicas da spec 004. Formato: Decisão / Por quê / Alternativas.

## R1 — Nome do destino de cada produto

- **Decisão**: o `Destino` da outbox é o código do produto: `CRM` e `TARSYSBOT`. Configuração: `Outbox:Destinos:CRM:Url|Segredo|SegredoAnterior` e `Outbox:Destinos:TARSYSBOT:...` (spec FR-017, Q3 A). E-mails seguem com o destino `SMTP` da 001.
- **Por quê**: um destino por produto, sem tabela de mapeamento; o produto do evento já é o nome do destino. Destino sem configuração deixa o evento `Pendente` com aviso no log (001).
- **Alternativas**: tabela `gestao.DestinoWebhook` (recusada no G1, Q3).

## R2 — Onde os eventos são gravados

- **Decisão**: chamadas explícitas à outbox dentro dos handlers, na transação do command (pipeline Log → Validação → Transação da 001). Dois serviços de aplicação concentram a montagem:
  - `AvisosProdutos` (Application/Gestao): `ProvisionarAsync(empresa, licença)` grava `TenantProvisionado` v2; `ConfiguracaoAlteradaAsync(empresaId, produto?)` grava `ConfiguracaoTenantAlterada` v1 para o produto dado ou para todos os produtos com licença não cancelada.
  - `AcessoRevogado`: gravado pela implementação de `IRevogacaoSessoes` (R6), único ponto por onde toda revogação de acesso já passa.
- **Por quê**: segue o padrão já usado (`IOutbox.Gravar` no handler); payload depende de leituras (unidades, licença, módulos) que o handler já tem; fácil de testar por handler.
- **Alternativas**: domain events despachados por interceptor do EF (o projeto não tem esse mecanismo; o payload exigiria leituras dentro do interceptor); interceptor que detecta mudanças nas entidades (implícito, difícil de saber quais produtos avisar).

## R3 — Montagem da configuração e ETag

- **Decisão**: query `ObterConfiguracaoQuery(tenantId, produto)` em Application/Gestao, lendo pelo `GestaoDbContext` com `AsNoTracking` e projeções (empresa, licença do produto, módulos do produto, parâmetros de módulo do produto, unidades). Ordem estável (unidades por nome e id, módulos por código, parâmetros por chave). `versao`/`ETag` = `W/"<base64url dos 16 primeiros bytes do SHA-256>"` do JSON da configuração serializado **sem** `versao` e `geradoEm`. 304 quando alguma tag do `If-None-Match` bate, ou `*`.
- **Por quê**: o ETag muda exatamente quando o conteúdo muda (SC-004), sem coluna de versão espalhada por várias tabelas e sem depender de relógio.
- **Alternativas**: contador de versão por empresa incrementado em cada command (migração nova e risco de esquecer um command); `xmin` das linhas (várias tabelas, não compõe bem).

## R4 — Autorização do endpoint de configuração

- **Decisão**: política nova `ServicoConfiguracao` sobre o esquema de validação do OpenIddict: exige `aud = BACKOFFICE`, escopo `backoffice.configuracao`, `client_id` de serviço; o produto permitido vem do cliente (`crm-api → CRM`, `bot-api → TARSYSBOT`), mapa fixo em código ao lado do `ClientesOidc`. Produto diferente → 403 `PROIBIDO`. Controller novo `ConfiguracaoController` em `Controllers/Integracao/`, fora do `[AdministrativeAccess]`; o teste de arquitetura passa a exigir, para cada controller, `[AdministrativeAccess]` **ou** a política `ServicoConfiguracao` **ou** estar na lista pública (autenticação/OIDC).
- **Por quê**: o token de serviço não tem `tenant_id` (003); o serviço é confiável para ler qualquer empresa do seu produto, mas não do outro (SC-007, Art. II).
- **Alternativas**: aceitar também o staff (não pedido; o painel lê os dados pelas APIs do staff).

## R5 — Catálogo de módulos (Q2 A)

- **Decisão**: tabela `gestao.Modulo` (código PK, produto FK para `ProdutoTarsys`, nome, ordem) com seed na migração `AdicionarModulosProduto`:
  - CRM: `CRM.CORE`, `CRM.VENDA_RAPIDA`, `CRM.IMPORTACAO`, `CRM.FUNIL`, `CRM.INTERACOES` (catálogo de `crm-server/docs/arquitetura/02-modulos.md`);
  - Bot: `BOT.CORE`, `BOT.ATENDIMENTO`, `BOT.AUTOMACOES`, `BOT.CAMPANHAS`, `BOT.FLUXOS`.
  Toda licença do produto liga todos os módulos dele. `limites` = `{}`; a descrição de `limites` no schema passa a dizer "chave ausente = sem limite".
- **Por quê**: o CRM recusa módulo ausente (`MODULO_NAO_LICENCIADO`); um seed é o menor passo que não trava o piloto e já é a tabela que o catálogo futuro vai usar.
- **Alternativas**: lista em `appsettings` (some quando o catálogo vier, sem FK); escolha por licença (recusada no G1).
- **Nota**: os outros módulos citados nas docs do CRM (`CRM.ESTOQUE`, `CRM.CAIXA` etc.) ainda não estão no catálogo de módulos do CRM; entram quando o CRM os declarar. Acrescentar módulo é migração aditiva.

## R6 — `AcessoRevogado` na revogação existente

- **Decisão**: a porta muda para `RevogarAsync(Revogacao pedido, CancellationToken ct)`, com `record Revogacao(Guid AcessoId, Guid? Exceto, MotivoRevogacao Motivo, IReadOnlyCollection<string> ProdutosAvisar)`. `MotivoRevogacao` é enum interno (`AcessoAlterado`, `AcessoDesativado`, `SenhaProvisoria`, `SenhaTrocada`, `SenhaRedefinida`) com o mapa para o `motivo` do evento (`Desativado`, `Alterado`, `SenhaAlterada`). Os handlers capturam `acesso.Produtos` **antes** de alterar (FR-011). A implementação (Infrastructure) faz o que já fazia e, para cada produto de cliente da lista, grava `AcessoRevogado` v1 com `revogadoEm` = o mesmo `agora` da revogação truncado para o segundo.
- **Por quê**: os cinco pontos de revogação já passam por essa porta; o mapa de motivos fica num lugar só; a lista explícita evita ler o estado "depois" da alteração por engano.
- **Alternativas**: ler os produtos do banco sem rastreamento dentro da implementação (funciona antes do `SaveChanges`, mas é implícito e frágil).

## R7 — `revogadoEm` truncado para baixo

- **Decisão**: `revogadoEm = floor(agora, 1 s)`. O produto recusa `iat < revogadoEm`.
- **Por quê**: um token emitido depois da revogação, no mesmo segundo, tem `iat = revogadoEm` e é aceito (sem laço de 401 → renovação → 401). Um token emitido **antes** da revogação mas no mesmo segundo continua aceito até vencer: risco aceito na visão §7.5 (janela ≤ 1 s de emissão, token de 10 min). Arredondar para cima recusaria o token novo.
- **Alternativas**: milissegundos no evento (o `iat` não tem fração; o produto teria de truncar e voltaria ao mesmo caso).

## R8 — Desativar empresa e o limite entre módulos

- **Decisão**: `MudarSituacaoEmpresaCommand(Id, Acao)` em Gestao, com `Empresa.Desativar()` / `Reativar()` no domínio (erro `REGRA_NEGOCIO` se já estiver na situação; a empresa TARSYS, do staff, não pode ser desativada). A revogação de todas as sessões usa uma porta nova em `Application/Contratos`: `ISessoesDaEmpresa.RevogarTodasAsync(empresaId)`, implementada em Infrastructure sobre o contexto da Identidade (encerra sessões de login e revoga autorizações e tokens OIDC de cada acesso da empresa, registro de autenticação com motivo `EmpresaDesativada`), sem `AcessoRevogado`. Guardas de empresa desativada (FR-015) em `RegistrarLicenca`, `CriarUnidade` e `CriarAcesso` (Identidade lê pela `IGestaoConsulta`, que já devolve `Ativa`).
- **Por quê**: mesmo padrão da R11 da 003 (contrato fora dos dois módulos, Art. III); o teste de fronteira continua valendo.
- **Alternativas**: Gestao chamando a Identidade direto (viola o Art. III); evento interno assíncrono (sessões cairiam depois da resposta).

## R9 — Licença cancelada na renovação (FR-016)

- **Decisão**: nada novo no código: o `EmitirTokenHandler` já confere empresa ativa e licença não cancelada a cada emissão, e a renovação passa por ele. Entra um teste de integração que cancela a licença e renova (espera `invalid_grant`/recusa) para travar o comportamento.

## R10 — Reenvio da outbox e auditoria explícita

- **Decisão**: porta `IOutboxAdministracao` (Application/Abstractions) com `ListarFalhasAsync(filtro, página)`, `ReenviarAsync(id)` e `ReenviarDestinoAsync(destino)`, implementada em Infrastructure sobre o `ComumDbContext` (update direto: `Status = Pendente`, `Tentativas = 0`, `ProximaTentativaEm = agora`, `UltimoErro` mantido até a próxima tentativa). A lista nunca projeta `Conteudo`. Como `OutboxMensagem` fica fora da auditoria automática, entra a porta `IAuditoria.Registrar(entidade, entidadeId, acao, empresaId, detalhe)` (grava `RegistroAuditoria` na mesma transação), usada pelo reenvio (com a quantidade) e pelo reprovisionamento (FR-009). Controller `StaffOutboxController` com `[AdministrativeAccess]`.
- **Por quê**: o reenvio é operação de infraestrutura; a regra "só Falhou volta" é simples e fica na implementação, com teste.
- **Alternativas**: tirar a exclusão da auditoria de `OutboxMensagem` (auditaria toda entrega do worker).

## R11 — Testes de contrato contra os JSON Schemas

- **Decisão**: validador mínimo de JSON Schema nos testes (`tests/.../Infra/ValidadorSchema.cs`), cobrindo só as palavras usadas nos 4 schemas: `type` (inclusive lista), `required`, `properties`, `additionalProperties` (bool e schema), `enum`, `const`, `pattern`, `minLength`, `minItems`, `uniqueItems`, `items`, `minimum`, `propertyNames`, `format: date-time|uuid`, `$ref` local. Um teste garante que nenhum schema usa palavra fora dessa lista.
- **Por quê**: sem pacote novo (Art. IX). O `JsonSchema.Net` 9.x deixou de ser MIT (licença própria no NuGet); a 7.x MIT é antiga.
- **Alternativas**: `JsonSchema.Net` (licença), `NJsonSchema` (draft 4, peso de geração de código), validar só os exemplos com Node (não testa o corpo real).

## R12 — Parâmetros do produto (Q4 A)

- **Decisão**: entram na configuração as definições cujo `Modulo` começa com `CRM.` (CRM) ou `BOT.` (Bot), com o valor resolvido (Empresa → Sistema) e `escoposPermitidos` mapeando `Empresa → Tenant`. O `DefinirValorParametroHandler` (sem endpoint) grava `ConfiguracaoTenantAlterada` quando a definição é de módulo de produto com licença não cancelada. Hoje não há definição desse tipo: lista vazia, regra testada com uma definição criada no teste.
- **Por quê**: a regra fica implementada e testada sem criar a API de parâmetros.

## R13 — Receptor no formato do CRM e validador da §7.5 (FR-021)

- **Decisão**: reaproveitar o `ReceptorWebhookFalso` da 001 (verifica HMAC e headers) com dois destinos (`CRM`, `TARSYSBOT`) no `BackofficeFactory`; um `ValidadorTokenProduto` de teste valida o JWT pelo JWKS (como na 003) e aplica a regra `iat < revogadoEm` com o mapa `acessoId → revogadoEm` alimentado pelos eventos recebidos.
- **Por quê**: prova o "Pronto quando" sem depender do CRM.
