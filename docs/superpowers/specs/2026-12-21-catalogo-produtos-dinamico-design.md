# Catálogo de produtos dinâmico — desenho

Data: 21/12/2026. Origem: análise da feature 010 (sessão por produto) [Lucas, 21/12].

## Intenção e porquê

Para a 010 funcionar, o Tarsys Agro precisa existir como produto. Hoje, cadastrar um produto novo exige mudar o código. A tabela `ProdutoTarsys` já existe (código, nome, `Licenciavel`) e `Modulo` e `Plano` já apontam para ela. Mesmo assim, a lista `CRM`/`TARSYSBOT` aparece copiada em cerca de 22 pontos: validators, domínio, emissão de token e roteamento de avisos. O prefixo de módulo (`CRM.`/`BOT.`) também está escrito em 3 lugares.

Lucas: "toda vez que eu for cadastrar um produto novo eu preciso mexer no código? isso não está certo".

**Objetivo:** cadastrar um produto novo passa a ser **dados + configuração**, sem mudar regra no código. Os dados são um registro criado pela API do staff. A configuração são os clientes OIDC e o destino de webhook no `appsettings` de cada ambiente.

## Objetivos

- `POST /api/v1/staff/produtos` cria um produto. `GET` lista. `PATCH` renomeia.
- `POST`/`PATCH /api/v1/staff/produtos/{produto}/modulos` cria módulos e os renomeia ou reordena.
- Todo ponto que hoje compara com `CRM`/`TARSYSBOT` passa a consultar o catálogo.
- Cada cliente OIDC diz na configuração qual produto atende. A emissão de token deixa de ter `crm-web`/`bot-web`/`crm-api`/`bot-api` fixos.
- O prefixo de módulo passa a ser coluna do produto.
- **Pronto quando:** em ambiente de teste, o staff cria o produto `AGRO` (prefixo `AGRO.`) pela API, e o `appsettings` ganha `agro-web` e `agro-api` com `Produto = AGRO`. Sem nenhuma mudança de código, o staff consegue:
  - criar módulo `AGRO.CORE`, plano e preço do Agro;
  - emitir licença e liberar o produto num acesso;
  - fazer o login em `agro-web` receber um token com `aud = AGRO`;
  - abrir sessão de suporte no Agro;
  - consultar `/configuracao?produto=AGRO` com o token de `agro-api`.

  Um teste de integração cobre esse caminho. CRM e Bot continuam idênticos: os testes atuais passam sem alteração de comportamento.

## Não-objetivos

- Excluir ou desativar produto. Licenças, planos e faturas apontam para ele. Fica para depois, se surgir a necessidade.
- Cadastrar cliente OIDC ou destino de webhook pela API. As URLs mudam por ambiente e continuam na configuração. Um cliente novo continua exigindo reiniciar a API, como hoje.
- Tela do staff. É trabalho do front.
- Sessão e token por produto. Isso é a 010 (que passa a ser 011, ver "Ordem").

## Antiobjetivos

- Cache do catálogo em memória. Com mais de uma instância, uma delas recusaria o produto recém-criado.
- Mudar o comportamento de CRM ou Bot. Mesmos códigos, mesmos prefixos e mesmo contrato de token e de eventos.
- Generalizar as regras dos clientes do próprio Backoffice. `backoffice-web` (só staff) e `conta-web` (Administrador e Gerente) continuam no código, porque são regras do Backoffice e não de produto.

## Restrições

- Clean Architecture e CQRS manual do projeto (`ICommand`/`ICommandHandler`, `Result`, FluentValidation). Controllers em `Controllers/Gestao`, seguindo `StaffParametrosController`.
- Migration EF para a coluna nova, com `CRM.` e `BOT.` preenchidos nos registros existentes. O seed atual continua.
- Respostas de erro no padrão `ProblemDetails` que já existe. Mensagens como "Produto deve ser CRM ou TARSYSBOT." viram "Produto desconhecido." ou listam os códigos do catálogo.
- O código do produto é o mesmo valor de `aud`, de `Licenca.Produto`, de `Plano.Produto` e de `Acesso.Produtos`. Não muda depois de criado.

## Abordagens consideradas

| | Abordagem | Troca |
|---|---|---|
| **A (escolhida)** | Porta `ICatalogoProdutos` lida do banco a cada uso | Uma consulta a mais, pela chave, numa tabela minúscula. Vale na hora em todas as instâncias, sem invalidação. Segue o precedente de `IParametros`. |
| B | Catálogo em cache na memória, invalidado ao criar | Validações síncronas, mas com mais de uma instância o produto novo é recusado até o cache vencer. |
| C | Só a FK do banco recusa produto desconhecido | Não cobre filtros, token nem roteamento, e o erro sai ruim. |

Lucas escolheu **A** [21/12]. A forma de cadastro, **API do staff** em vez de migration ou seed, também é escolha do Lucas [21/12].

## Desenho

### Domínio

- `ProdutoTarsys` ganha `PrefixoModulo` (ex.: `AGRO.`), obrigatório e único. A migration preenche `CRM.`, `BOT.` e `BACKOFFICE.`. Ganha também a fábrica `Criar(codigo, nome, prefixo)`, que valida o formato e cria sempre com `Licenciavel = true`, e o método `Renomear(nome)`. **[Decisão minha]** O `BACKOFFICE` é o único produto não licenciável e só existe pelo seed. A API não cria produto não licenciável, e assim a regra genérica de token nunca se aplica a ele.
- **[Decisão minha] "Módulo de produto" = módulo cujo prefixo é de um produto licenciável.** Toda troca de `StartsWith("CRM.")`/`StartsWith("BOT.")` pelo catálogo filtra `Licenciavel`. Por isso:
  - `PorModuloAsync("BACKOFFICE.AUTH")` continua sem avisar ninguém em `AvisosProdutos`;
  - os parâmetros `BACKOFFICE.*` continuam protegidos em `ParametroDefinicao.Editar`.
- `ParametroDefinicao.CriarDeProduto` deixa de ter `CRM.`/`BOT.` fixos. Recebe o produto do catálogo (licenciável) dono do módulo. O prefixo da chave é o prefixo do módulo em minúsculas, por exemplo `AGRO.` → `agro.`. Para CRM e Bot, isso dá o mesmo `crm.`/`bot.` de hoje.
- As constantes `ProdutoTarsys.Crm`/`TarsysBot` podem continuar **só** no seed, nas migrations e nos testes. Nenhuma regra pode usá-las.
- `Acesso` e `SessaoSuporte` perdem as listas estáticas. Quem valida os produtos é o handler, com o catálogo, antes de chamar o domínio. Se o domínio precisar conferir, recebe os códigos válidos como parâmetro.
- `Plano.PrefixoModulo(produto)` sai. O prefixo vem do catálogo.

### Application

- Porta `ICatalogoProdutos`:
  - `Task<ProdutoCatalogo?> ObterAsync(string codigo, ct)`;
  - `Task<IReadOnlyList<ProdutoCatalogo>> ListarAsync(ct)`;
  - `Task<ProdutoCatalogo?> PorModuloAsync(string modulo, ct)`, que acha pelo prefixo;
  - `ProdutoCatalogo` = código, nome, licenciável, prefixo.
- "Produto de cliente" = `Licenciavel == true`. Substitui `EventosProdutos.ProdutosDeCliente`, `SessaoSuporte.Produtos`, `Acesso._produtosDoCliente`, `RegrasCobranca.Produtos` e `RegrasPlanos.Produtos`. `RegrasParametro.Produtos` = todos, incluindo o `BACKOFFICE`.
- Validators trocam `Must(lista.Contains)` por `MustAsync(catalogo...)`.
- `AvisosProdutos` (roteamento de aviso de parâmetro) usa `PorModuloAsync`.
- Feature nova em `Gestao/Features/Produtos`:
  - `CriarProdutoCommand`: código no formato `^[A-Z][A-Z0-9_]{1,19}$`, nome obrigatório, prefixo = `^[A-Z][A-Z0-9_]*\.$`. Código e prefixo únicos, 409 se repetidos. Grava na auditoria, se a auditoria do staff já cobrir os cadastros da Gestão.
  - `RenomearProdutoCommand`.
  - `ListarProdutosQuery`, com projeção direta.
- **Módulos pela API [Lucas, 21/12]:** sem isso, um produto novo não tem plano nem licença sem migration.
  - `POST /api/v1/staff/produtos/{produto}/modulos` cria um módulo com `codigo`, `nome` e `ordem`.
    - O produto precisa existir e ser licenciável.
    - O código começa com o prefixo do produto e é único (409 se já existir).
    - `Modulo` ganha a fábrica `Criar` com essas regras. O construtor público continua só para o seed.
  - `PATCH .../modulos/{codigo}` renomeia e muda a ordem. O código e o produto não mudam.
  - Não há exclusão, porque planos e exceções de módulo apontam para ele.
  - **[Decisão minha]** Um módulo novo não entra sozinho em nenhum plano. Ele só passa a valer quando o staff edita um plano, e o aviso para os produtos sai por esse fluxo, como já acontece. Criar o módulo não emite evento.
  - O `GET produtos/{produto}/modulos` que já existe continua igual.

### Emissão de token e clientes OIDC

- `ClienteOidcOpcoes` ganha `Produto` (opcional). Exemplo em `appsettings`: `Oidc:Clientes:agro-web:Produto = AGRO` e `Oidc:Clientes:agro-api:Produto = AGRO`.
- `ClientesOidc.Regra(clienteId)` deixa de usar o `switch`:
  - `backoffice-web` e `conta-web` continuam com as regras fixas de hoje;
  - para os outros clientes, o produto vem da configuração. Aceita qualquer cargo exceto `StaffTarsys`, como hoje para CRM e Bot, e `aud` = código do produto;
  - cliente sem `Produto` e fora dos dois do Backoffice é recusado.
- Como a Application lê a configuração: **[Builder]** uma porta `IClientesProduto` (`ProdutoDoCliente(clienteId)`) implementada na Api a partir das opções.
- Token de serviço: `ClientesServico.EhServico` e o mapa em `ServicoConfiguracao` passam a usar a mesma porta. Um cliente confidencial com `Produto` é cliente de serviço daquele produto.
- Suporte: hoje só `crm-web`/`bot-web` aceitam `suporte_sessao_id`. Passa a ser "qualquer cliente com `Produto` licenciável".
- **[Decisão minha]** `Suporte:UrlEntrada:<PRODUTO>` também faz parte da configuração de um produto novo. Hoje `EnderecosSuporte.Validar` derruba a API quando há uma chave fora de `SessaoSuporte.Produtos`. Passa a ser só um aviso no log, com a mesma regra de `CadastroClientesOidc`. Abrir sessão de suporte num produto sem URL configurada é recusado, como hoje.
- Ao subir, `CadastroClientesOidc` registra no log um aviso quando um cliente aponta para um produto que não existe no catálogo. Não derruba a API, porque o produto pode ser criado depois.

### Eventos e webhooks

- Destino por produto continua em `Outbox:Destinos:<produto>`. Evento para produto sem destino configurado fica `Pendente`, com um aviso no log (`ProcessadorOutbox`), e é entregue quando o destino for configurado. Esse comportamento não muda.

### Contratos e documentação

- `docs/contratos/token.md`: `aud` = código do produto do catálogo, em vez da lista fixa.
- `visao-e-arquitetura.md` §8.1: produto é cadastro do staff. Acrescentar o passo a passo "como lançar um produto novo":
  - a API;
  - no `appsettings`, os clientes `Oidc:Clientes:*` com `Produto`;
  - o destino `Outbox:Destinos:<produto>`;
  - `Suporte:UrlEntrada:<produto>`.
- Contrato novo da API `staff/produtos` na pasta de contratos, seguindo os outros contratos do staff.

## Ordem

Esta feature vira a **010 `catalogo-produtos`**. A sessão por produto passa a ser a **011**, que depende da 010. A renumeração no `roadmap-features.md` e o link na §7.5 entram junto com a 010.

## Testes

- Unitários:
  - `CriarProdutoCommandValidator` (formato e unicidade) e `ProdutoTarsys.Criar`;
  - `Modulo.Criar` (prefixo do produto, produto não licenciável recusado);
  - a regra de cliente → produto na emissão de token;
  - o filtro `Licenciavel`: os parâmetros `BACKOFFICE.*` continuam protegidos e sem aviso.
- Integração (`WebApplicationFactory` + Testcontainers, como hoje): o caminho do "Pronto quando" com um produto `AGRO` criado pela API e um cliente `agro-web` na configuração de teste.
- Regressão: a suíte atual de CRM e Bot passa sem mudar asserções de comportamento. Só podem mudar textos de mensagem de erro.

## Deixado para quem constrói

- Onde mora a porta `IClientesProduto` e como as opções chegam até ela.
- Formato final das mensagens de erro de produto desconhecido.
- Se `ProdutoCatalogo` merece um índice único em `PrefixoModulo` só no banco ou também no domínio. Recomendado: nos dois.
