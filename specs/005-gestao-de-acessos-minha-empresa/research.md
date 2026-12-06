# Research: Gestão de acessos ("Minha empresa")

Decisões técnicas da 005. Legenda como na spec: **[Lucas]**, **[Proposta]**, **[Builder]**.

## R1. Quem pede: o "ator" dos casos de uso de acessos **[Proposta]**

- **Decisão:** os commands e queries de acessos da 003 passam a receber um `AtorAcessos`: `Staff`, `Administrador(acessoId)` ou `Gerente(acessoId, unidades)`. As rotas do staff passam `AtorAcessos.Staff` (comportamento igual ao de hoje); as rotas do cliente montam o ator a partir do token.
- **Como o ator do cliente é montado (FR-003):** o controller passa só o `sub` (id do acesso) e o `tenant_id`. Um serviço da Application (`ResolverAtor`) lê o acesso no banco: precisa existir, ser da empresa do token, estar `Ativo` e ter cargo `Administrador` ou `Gerente`; as unidades são as **ativas** dele (como no token). Senão → 403 `PROIBIDO`. Assim, um rebaixamento ou uma unidade tirada valem já no pedido seguinte, sem esperar o token vencer.
- **Onde ficam as regras:** uma classe pura `PoliticaAcessos` (Application, sem I/O) com `PodeVer(ator, acesso)`, `ConferirCriacao(ator, cargo, unidades)`, `ConferirAlteracao(ator, acesso, cargo)`, `MesclarUnidades(ator, antes, pedidas)` e `EhOProprio(ator, acesso)`. Os handlers chamam a política antes das regras que já existem (`RegrasAcesso`). Testável em unitário, sem banco.
- **Por quê:** reaproveita os casos de uso (FR-011) e deixa a diferença "quem pode o quê" num lugar só. 
- **Alternativas descartadas:** handlers novos só para o cliente (duplicaria criar/alterar/desativar e as regras do último Administrador, revogação e `AcessoRevogado`); filtro global do EF por `tenant_id` (as rotas do staff leem qualquer empresa e o Gerente precisa de um filtro por unidade, que o filtro global não resolve sozinho).

## R2. Autorização das rotas do cliente **[Proposta]**

- **Decisão:** política nova `MinhaEmpresa` (Api/Seguranca), no padrão da `ServicoConfiguracao` da 004: esquema de validação do OpenIddict (Bearer), token com `aud = BACKOFFICE`, `client_id = conta-web`, escopo `backoffice.acessos` e cargo `Administrador` ou `Gerente`. Falha → 403 `PROIBIDO`; sem token → 401. O `X-Chave-Staff` não vale nessas rotas.
- **Teste de arquitetura:** a regra "todo controller tem `[AdministrativeAccess]` ou a política `ServicoConfiguracao`" passa a aceitar também `MinhaEmpresa`.
- **Por quê:** o mesmo token não pode servir para a API do staff e vice-versa (US3-4); a checagem fica na borda, e a regra fina (cargo, unidades) no R1.

## R3. Listagem paginada com o filtro do Gerente **[Proposta]**

- **Decisão:** método novo na consulta de acessos (`IConsultasAcessos.ListarPaginaAsync`), projeção com `AsNoTracking`, que recebe a empresa, os filtros (situação, unidade, busca), a página e o alcance: "todos" (Administrador) ou "colaboradores com pelo menos uma destas unidades" (Gerente). O filtro do Gerente vira `Cargo = Colaborador AND EXISTS (AcessoUnidade com UnidadeId IN (...))` no SQL. Ordem: nome, depois id (estável entre páginas).
- **Itens:** `id`, `nome`, `usuario`, `email` (completo, Q2), `cargo`, `unidades`, `produtos`, `situacao`, `versao`; `total` conta com os mesmos filtros.
- **A lista do staff não muda** (sem paginação, mesma forma): o painel continua igual.
- **Alternativa descartada:** filtrar em memória depois de ler tudo (não escala e complica o `total`).

## R4. Gerente alterando unidades: mesclar **[Proposta, visão §7.8]**

- **Decisão:** `novas = (antes − unidadesDoGerente) ∪ pedidas`, com `pedidas ⊆ unidadesDoGerente` (senão 403 `CARGO_NAO_PERMITIDO`). O Gerente manda só as unidades dele que quer deixar; as outras do colaborador ficam. Se o resultado ficar vazio → 400 `VALIDACAO` (regra que já existe no domínio).
- **Administrador e staff:** substituem a lista inteira, como hoje.

## R5. O que o `PUT` do cliente altera **[Proposta, fluxo 09]**

- **Decisão:** `cargo`, `unidades`, `produtos` e `versao`, como no fluxo 09. Nome, e-mail e "pedir código por e-mail" (`doisFatores`) continuam só no staff nesta feature; o caso de uso recebe os valores atuais para esses campos.
- **Por quê:** o fluxo 09 já definiu o corpo; e-mail é a credencial de recuperação, e trocá-lo pelo cliente pede um fluxo de confirmação que não está no escopo.

## R6. Erros: 404 fora do alcance, 403 por cargo **[Proposta, sobre a visão §7.8]**

- Acesso de outra empresa ou fora do alcance do Gerente → 404 `NAO_ENCONTRADO` em todas as rotas, para não revelar que existe.
- Cargo que não pode (Gerente criando Gerente, dando unidade que não tem, mudando cargo), último Administrador e ação sobre o próprio acesso (Q4) → 403 `CARGO_NAO_PERMITIDO`.
- A ordem é: ator (403 `PROIBIDO`) → próprio acesso (403) → alcance (404) → cargo e unidades (403) → regras da 003 (422, 409, 400). **[Builder, 06/12]** O próprio acesso vem antes do alcance porque o Gerente não está no próprio alcance (só vê colaboradores): na ordem inversa ele receberia 404, e a Q4 pede 403. Não revela nada, já que é o acesso de quem pede.

## R7. `GET /api/v1/empresa` **[Proposta]**

- **Decisão:** query nova na Identidade que usa a `IGestaoConsulta` da 003 (empresa, unidades, licenças não canceladas) e uma contagem própria: `vagasUsadas` = acessos não desativados (Pendente ou Ativo) da empresa com o produto. `vagasTotal = null` até a 007 (FR-017). Para o Gerente, `unidades` só as dele.
- **Por quê:** a contagem já serve para a 007; não há limite agora.

## R8. Auditoria **[Proposta]**

- **Decisão:** nada novo. O interceptor de auditoria da 001 já grava quem fez a partir do `IUsuarioAtual`, que lê `sub`, `tenant_id` e `name` do token; nas rotas do cliente esses campos vêm do token do `conta-web`. Teste de integração confere o registro com o id e o nome de quem pediu.

## R9. Chave do staff **[Lucas, 06/12, Q1]**

- **Decisão:** nenhum código muda. Os fluxos `00`, `10`, `13` e `14` trocam "até a 005" por "até o painel do staff ter login". A remoção vira uma tarefa própria quando o painel tiver login.

## R10. Contrato e testes **[Proposta]**

- **Contrato:** [`contracts/minha-empresa-api.openapi.yaml`](contracts/minha-empresa-api.openapi.yaml), conferido nos dois sentidos contra o OpenAPI gerado, com o leitor `OperacoesOpenApi` da 004.
- **Testes de integração:** tokens do `conta-web` emitidos pelo servidor de teste com o `ClienteOidc` da 003 (navegador + front de login + PKCE), um por ator: Administrador e Gerente da empresa A, Gerente da unidade B, Administrador da empresa B, Colaborador. Tabela de isolamento por rota (FR-020) como teoria parametrizada.
- **Nenhum pacote novo.**
