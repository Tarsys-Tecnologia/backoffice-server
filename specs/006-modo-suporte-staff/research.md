# Research: Modo suporte do staff

Decisões técnicas da 006. Legenda como na spec: **[Lucas]**, **[Proposta]**, **[Builder]**. Nenhuma pesquisa externa foi necessária: tudo se apoia no OpenIddict, nas portas e nos testes que a 003, a 004 e a 005 já usam.

## R1. Sessão de suporte como agregado da Identidade **[Proposta]**

- **Decisão:** entidade `SessaoSuporte` no schema `identidade` (tabela prevista na visão §11), com fábrica `Abrir(staffAcessoId, staffNome, empresaId, produto, motivo, duracao, agora)` e método `Encerrar(porAcessoId, porNome, motivo, agora)`. A situação (`Ativa`, `Encerrada`, `Expirada`) é **calculada** por `Situacao(agora)`; nenhuma coluna de situação e nenhum processo de fundo.
- **Regras no domínio:** motivo de 10 a 500 caracteres depois do `Trim`; produto `CRM` ou `TARSYSBOT`; duração positiva; `Encerrar` numa sessão que não está `Ativa` → erro `CONFLITO`.
- **Nomes guardados na abertura e no encerramento** (`StaffNome`, `EncerradaPorNome`): a lista não precisa juntar com `Pessoa`, e o registro mostra o nome de quando aconteceu.
- **Empresa sem FK** (Art. III): `EmpresaId` é só um uuid; a existência e o código vêm da `IGestaoConsulta` da 003.
- **Alternativa descartada:** coluna `Situacao` atualizada por um job ao vencer (mais uma peça para falhar; a hora do fim já está gravada).

## R2. Abrir sessão: quem pede e as recusas **[Proposta; Lucas, Q1 e Q3]**

- **Quem pede:** o controller lê o `sub` do token do `backoffice-web`. Sem `sub` (a chave `X-Chave-Staff`) → 403 `PROIBIDO` (FR-007). O handler relê o acesso: precisa ser `StaffTarsys` e `Ativo`, senão 403 `PROIBIDO` (mesmo princípio da 005, FR-003: o banco manda, não as claims).
- **Ordem das validações:** corpo (400 `VALIDACAO`: produto fora de `CRM`/`TARSYSBOT`, motivo fora do tamanho, empresa `TARSYS`) → quem pede (403) → empresa existe (404) → sessão ativa igual (409 `CONFLITO` com o id no `detail`) → grava.
- **Duração:** `auth.suporte.duracaoMinutos` lido no escopo **Sistema** (`empresaId = null`). O parâmetro aceita escopo Empresa no seed, mas o prazo do suporte é política da Tarsys, não do cliente; a sobrescrita por empresa é ignorada aqui. **[Proposta]**
- **Empresa desativada ou sem licença na abertura:** a abertura **não** recusa (a spec só exige empresa existente, FR-003); a recusa acontece no authorize (Q6, R4), e o fluxo 15 orienta o painel a mostrar a situação da empresa e da licença, que ele já tem pelas telas 10 e 12. **[Proposta]**
- **Corrida no 409 (Q3):** dois cliques ao mesmo tempo podem abrir duas sessões iguais. O handler confere dentro da transação; o risco é baixo (um staff, um clique) e o efeito é inofensivo (duas sessões com prazo). Um índice único não serve porque "ativa" depende da hora. **[Proposta]**

## R3. `urlEntrada` por configuração **[Lucas, Q5]**

- **Decisão:** seção `Suporte:UrlEntrada:<PRODUTO>` (ex.: `Suporte__UrlEntrada__TARSYSBOT` no Render) com o marcador `{id}`; a resposta da abertura e o detalhe trazem `urlEntrada` com o id trocado. Sem configuração para o produto → `urlEntrada = null` e o painel mostra "endereço de suporte do produto não configurado".
- **Validação na partida:** valor presente MUST ser URL absoluta `https` (em Development/Testes, `http` também) e conter `{id}`; senão a aplicação não sobe (como `Login:UrlFront`).
- **Por quê:** o authorize precisa sair do front do produto (PKCE e `redirect_uri` são dele); o painel só abre o link.

## R4. Authorize e token de suporte: um caminho dentro do `EmitirToken` **[Proposta; Lucas, Q1 e Q6]**

- **Decisão:** `EmitirTokenCommand` ganha `SuporteSessaoId` (opcional). Sem ele, o handler segue exatamente como hoje. Com ele, depois das conferências da sessão de login (concluída, ativa, ocioso e máximo do cargo — que continuam valendo para o staff):
  1. cliente OIDC é `crm-web` ou `bot-web` (senão `PROIBIDO` → `access_denied`);
  2. o acesso da sessão de login é `StaffTarsys` ativo;
  3. a sessão de suporte existe, está `Ativa` e é desse staff;
  4. o produto do cliente OIDC é o da sessão de suporte;
  5. a empresa cliente está ativa e tem licença não cancelada do produto (Q6).
  Qualquer falha → `PROIBIDO` (authorize: `access_denied`; token: `invalid_grant`), com a mesma descrição genérica ("Sessão de suporte inválida."), e o motivo interno no registro de autenticação (R7).
- **Não se confere:** produtos liberados no acesso do staff nem `MaxUsuarios` do cliente (FR-013).
- **`DadosToken`** ganha `Suporte` (opcional): `SessaoSuporteId`, `StaffAcessoId`, `StaffNome`. Para o token de suporte: `EmpresaId` = cliente; `Cargo = "Administrador"`; `Unidades = null` (`"*"`); `Audiencia` do produto; `Amr` da sessão de login do staff.
- **Onde o parâmetro entra:** o `OidcController.Autorizar` lê `suporte_sessao_id` do pedido do OpenIddict (`pedido.GetParameter`); id malformado → `access_denied`. O redirecionamento para o front de login já preserva todos os parâmetros no `retorno` (003), então o staff que ainda não entrou volta ao authorize com o id.
- **Clientes sem suporte:** `suporte_sessao_id` em `backoffice-web` ou `conta-web` → `access_denied` (Q1).
- **Alternativa descartada:** um command separado para o suporte (duplicaria as regras de sessão de login, ocioso, máximo e atividade).

## R5. Claims, `act` e prazos **[Proposta, contrato `token.md`]**

- **`act`:** claim JSON (`JsonClaimValueTypes.Json`) `{ "sub": "<StaffAcessoId>", "name": "<StaffNome>", "suporte_id": "<SessaoSuporteId>" }`, destino só no access token. `sub`, `name`, `preferred_username` e `pessoa_id` são do staff (FR-010).
- **Claim interna `suporte_sessao_id`** no principal do código e do refresh token (destino vazio, como a `sessao_id` da 003). Na troca do código e na renovação, o `OidcController.Token` a lê e passa ao `EmitirTokenCommand`, que confere tudo de novo (FR-012).
- **Prazos (FR-011):** `exp` do access token = `min(auth.tokenAcesso.minutos, FimPrevisto − agora)`; refresh = `min(ocioso, fim do máximo da sessão de login, FimPrevisto − agora)`; id token com o mesmo limite do access token. Se faltar menos de 1 segundo, o handler recusa como vencida.
- **Teste de contrato:** o token de suporte validado só com o JWKS tem as claims da tabela do `token.md` e `act` como objeto.

## R6. Encerramento e `AcessoRevogado` **[Lucas, Q2 e Q4]**

- **Encerrar (manual, Q4):** qualquer staff (token com `sub`; a chave → 403 como na abertura). `SessaoSuporte.Encerrar` + `AcessoRevogado` v1 na outbox, no mesmo commit:
  - `tenantId` = empresa cliente, destino = produto da sessão, `acessoId` = `StaffAcessoId`, `revogadoEm` = agora truncado (regra R7 da 004), `motivo = "SuporteEncerrado"`.
- **Refresh tokens:** a renovação de uma sessão encerrada já falha pela conferência do R4 (`invalid_grant`). **Não** se revogam tokens no OpenIddict pelo `sub`: isso derrubaria também a sessão do staff no painel e as outras sessões de suporte dele. A revogação é lógica e exata para aquela sessão. **[Proposta]** (atende FR-014: nenhum refresh daquela sessão passa)
- **Acesso do staff revogado (FR-015):** a `RevogacaoSessoes` da 004 (desativação, alteração, troca/redefinição/senha provisória) passa a, quando o acesso é `StaffTarsys`, encerrar as sessões de suporte ativas dele com `AcessoDoStaffRevogado` e gravar um `AcessoRevogado` por sessão (empresa e produto de cada uma). Um ponto só, já chamado por todos esses casos de uso.
- **Vencimento no prazo (FR-016):** sem evento; os tokens não passam do `FimPrevisto` (R5).
- **Mesmo segundo:** um token emitido no mesmo segundo do encerramento é aceito pelo produto (regra `iat < revogadoEm`, R7 da 004), mas a renovação já falha; a janela é de no máximo o resto do token, limitado ao fim previsto. Aceito, como na 004.

## R7. Registro de autenticação **[Proposta]**

- **Eventos novos** em `EventoAutenticacao` (gravado como texto, sem migração para o enum): `SuporteAberto`, `SuporteEncerrado`, `SuporteEntrada` (código emitido no authorize de suporte) e `SuporteRecusado` (authorize de suporte recusado, motivo interno curto: `OutroStaff`, `ProdutoDiferente`, `SessaoInativa`, `EmpresaInativa`, `SemLicenca`, `ClienteSemSuporte`, `NaoEStaff`; acrescentados na implementação, confirmados pelo Lucas em 07/12: `SessaoInexistente` (id bem formado que não existe) e `IdInvalido` (id malformado, recusado no `OidcController` antes do caso de uso)). O registro é um comando à parte (`RegistrarRecusaSuporteCommand`), porque a transação do comando que recusou é desfeita.
- **Coluna nova** `SessaoSuporteId` (uuid, nulo) em `RegistroAutenticacao`, para achar tudo de uma sessão. `EmpresaId` do registro = empresa cliente; `AcessoId` = staff.
- **Renovações não geram registro** (a cada 10 min seria ruído; a entrada e o encerramento bastam para a investigação). O texto da FR-020 foi ajustado no plano de "cada token de suporte emitido" para "cada entrada no produto (authorize de suporte) e cada recusa". **[Proposta]**
- **Auditoria:** abrir e encerrar passam pelo interceptor da 001 como toda entidade da Identidade, com o staff como autor.

## R8. Consulta e lista **[Proposta]**

- **Query** com `AsNoTracking` e projeção para DTO: filtros `empresaId`, `staffId`, `produto`, `situacao` (traduzida em SQL: `Ativa` = sem encerramento e `FimPrevisto > agora`; `Expirada` = sem encerramento e `FimPrevisto <= agora`; `Encerrada` = com encerramento); ordem `IniciadaEm desc, Id desc`; paginação como na 005.
- **Empresa na resposta** (`id`, `codigo`, `nome`): os ids da página vão à `IGestaoConsulta` num método novo `EmpresasAsync(ids)` (uma consulta por página, sem join entre schemas). Empresa removida não existe (empresas não se apagam), então nunca falta.
- **Índices:** `(EmpresaId, IniciadaEm desc)` e `(StaffAcessoId, EmpresaId, Produto)` para o 409 e os filtros.

## R9. Testes **[Proposta]**

- **Unitário:** `SessaoSuporte` (abrir, validar motivo, situação por hora, encerrar uma vez) e a parte de suporte do `EmitirTokenHandler` (cada recusa e os prazos) com NSubstitute.
- **Integração (Testcontainers, `RelogioDeTeste` da 003):** helper novo `CenarioSuporte` (staff logado no `backoffice-web` com código do e-mail; empresa do piloto com licença do Bot) e o `ClienteOidc` ganha `AutorizarAsync` com parâmetros extras, usando o **mesmo** navegador (cookies) do login do staff.
- **Contrato:** `contracts/suporte-api.openapi.yaml` contra o OpenAPI gerado; schema `AcessoRevogado.v1` com `SuporteEncerrado` e exemplo novo em `docs/contratos/eventos/exemplos/`; token de suporte contra o `token.md`.
- **Webhook:** `ReceptorWebhookFalso` da 004 recebe o `AcessoRevogado` do encerramento.

## R10. Documentação **[Proposta; Lucas, nota do G1]**

- `docs/front/15-modo-suporte-staff.md` (novo), `00`, `01`, `07`, `README`.
- `docs/contratos/token.md` (token de suporte definido; credencial de integração por empresa → "previsto, sem número"), `eventos/AcessoRevogado.v1.schema.json` + exemplo + `eventos/README.md`.
- ADR-0011 de **Proposta** para **Aceita** com o que foi decidido (Q1–Q6); visão §7.6 e §7.8 com as marcas atualizadas; `docs/padroes/README.md` (seção 006); `docs/processo/homologacao-render.md` (variáveis `Suporte__UrlEntrada__*`, que o Lucas aplica).
