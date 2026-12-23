# 009 — Consulta de auditoria e credenciais de integração (design)

Data: 22/12/2026. Roadmap: [009](../../produto/roadmap-features.md#009--consulta-de-auditoria-e-credenciais-de-integração-lucas-1012) [Lucas, 10/12].

## Por quê

1. **Credenciais de integração.** Um produto precisa chamar outro em nome de uma empresa, por exemplo o CRM do piloto chamando o Bot. Hoje os únicos clientes de serviço são `crm-api` e `bot-api`. Eles vêm do `appsettings`, emitem `aud = BACKOFFICE` sem `tenant_id` e servem só para ler a configuração do Backoffice. Uma credencial nova exigiria deploy, e o token não diz de qual empresa é a chamada.
2. **Consulta de auditoria.** O staff precisa ver quem mudou o quê. A tabela `comum.Auditoria` já guarda tudo, mas não há consulta.

As duas partes são independentes. A auditoria mostra a criação e a revogação das credenciais, e isso entra no "pronto quando".

## Objetivos

- O staff cria uma credencial `client_credentials` para uma empresa e um produto licenciável. O segredo aparece uma vez só.
- O staff lista as credenciais de uma empresa (sem o segredo), revoga uma credencial e troca o segredo.
- O token da credencial leva:
  - `sub` = `client_id`;
  - `tenant_id` = empresa dona;
  - `aud` = código do produto chamado (ex.: `TARSYSBOT`);
  - escopo fixo `<código do produto em minúsculas>.integracao` (ex.: `tarsysbot.integracao`);
  - validade `auth.tokenAcesso.minutos` do Sistema;
  - nenhum refresh token.
- A emissão do token é recusada com `invalid_client` quando a credencial foi revogada ou a empresa está desativada.
- O staff consulta a auditoria numa lista paginada, com filtros e com o detalhe (antes e depois) de cada registro.

## Fora do escopo

Ficam para depois:
- tela do cliente para ver a auditoria ou as sessões de suporte;
- credencial criada pelo próprio cliente;
- exportação da auditoria;
- escopos finos por produto (decisão do Lucas: um escopo fixo por produto);
- expiração automática da credencial;
- limite de credenciais por empresa.

`crm-api` e `bot-api` continuam como estão.

## Antiobjetivos

- O segredo nunca aparece em log, auditoria, resposta de listagem ou banco em texto puro. O banco guarda só o hash, feito pelo OpenIddict.
- Revogar precisa valer na próxima troca por token, sem depender de cache. Os tokens já emitidos vencem sozinhos em até 15 min (10 por padrão).
- A auditoria é só leitura, e nenhum endpoint dela altera ou apaga registros.

## Abordagens consideradas

1. **A credencial vira um cliente do OpenIddict no banco, mais uma tabela nossa ligando o cliente a empresa e produto.** Escolhida pelo Lucas. O OpenIddict confere o segredo, como já faz com `crm-api`. A nossa tabela diz a empresa, o produto e a situação. Revogar apaga o cliente do OpenIddict, e a troca seguinte volta `invalid_client` sem código nosso. É pouco código, e o hash e a comparação do segredo ficam com a biblioteca.
2. **Tabela nossa com o hash do segredo, conferido na mão.** Descartada: exige desligar a autenticação de cliente do OpenIddict e reescrever hash, comparação em tempo constante e bloqueio. Traz mais risco e nenhum ganho.
3. **Credencial no `appsettings`, como `crm-api`.** Descartada: o staff não consegue criar em tempo de execução.

Para a consulta de auditoria não há alternativa real. É uma query paginada sobre `comum.Auditoria`, que já tem os campos e os índices `(EmpresaId, OcorreuEm)`, `(Entidade, EntidadeId, OcorreuEm)` e `(OcorreuEm)`.

## Desenho

### Credenciais

**Modelo.** Um agregado `CredencialIntegracao` no módulo Identidade, que já é dono do OIDC:
- `Id`;
- `EmpresaId`;
- `Produto` (código do catálogo);
- `ClientId`;
- `Descricao` (texto livre do staff, ex.: "CRM do piloto chamando o Bot", 3–150 caracteres);
- `CriadaEm`;
- `CriadaPor`;
- `RevogadaEm?`;
- `RevogadaPor?`;
- `SegredoTrocadoEm?`.

`ClientId` é único e gerado pelo Backoffice no formato `int-<produto em minúsculas>-<12 hex aleatórios>`. A tabela fica no esquema de Identidade, com uma migration nova.

**Criar.** `POST /api/v1/empresas/{empresaId}/credenciais-integracao` com `{ produto, descricao }`. Só staff, com a mesma autorização da API do staff.
- Empresa inexistente → 404.
- Produto inexistente ou não licenciável (ex.: `BACKOFFICE`) → 422.
- Descrição fora da faixa → 400.
- Caso de sucesso:
  1. gera o segredo (32 bytes aleatórios em base64url);
  2. cadastra o cliente no OpenIddict como confidencial, com a permissão do endpoint de token, o grant `client_credentials` e o escopo do produto;
  3. grava a credencial;
  4. responde 201 com `{ id, clientId, segredo }`.

  O segredo só aparece nessa resposta.

**Listar.** `GET /api/v1/empresas/{empresaId}/credenciais-integracao` devolve as credenciais da empresa, inclusive as revogadas, com situação `Ativa` ou `Revogada`. Cada item leva `id`, `clientId`, `produto`, `descricao`, `criadaEm`, `revogadaEm` e `segredoTrocadoEm`, nunca o segredo.

**Revogar.** `POST /api/v1/empresas/{empresaId}/credenciais-integracao/{id}/revogar` → 204.
- Marca a credencial como revogada e apaga o cliente do OpenIddict.
- Revogar de novo também responde 204 e não muda nada.
- Credencial de outra empresa → 404.

**Trocar o segredo.** `POST /api/v1/empresas/{empresaId}/credenciais-integracao/{id}/trocar-segredo` → 200 com `{ segredo }`.
- Gera um segredo novo e atualiza o hash no cliente do OpenIddict, e o segredo antigo para de funcionar na hora.
- Credencial revogada → 422.

**Emissão do token.** O `OidcController` já desvia `client_credentials` para `TokenDeServicoAsync`. O handler passa a reconhecer a credencial pelo `client_id` (uma consulta na nossa tabela). Para uma credencial:
- **Recusa com `invalid_client`:** empresa desativada. A credencial revogada nem chega ao handler: revogar apaga o cliente do OpenIddict, que recusa a troca antes.
- **Recusa com 400 `invalid_scope` ou `invalid_request` (o que o OpenIddict já devolve):** escopo pedido diferente do escopo do produto.
- **Sucesso:** token com as claims dos Objetivos.

Para `crm-api` e `bot-api` nada muda.

**Escopos.** O OpenIddict só aceita escopos registrados. Os escopos `<produto>.integracao` são cadastrados como escopos do OpenIddict no banco quando a primeira credencial do produto é criada, porque um produto novo do catálogo (010) não pode depender de reiniciar a API. Se duas criações simultâneas tentarem cadastrar o mesmo escopo, a violação de unicidade é tratada como "já existe".

**Auditoria das ações.** Criar, revogar e trocar o segredo gravam registro em `comum.Auditoria` pelo `IAuditoria` existente, com entidade `CredencialIntegracao`, a empresa dona e quem fez. O detalhe leva `produto`, `clientId` e `descricao`, nunca o segredo.

- A entidade é marcada `SemAuditoria`, para o `AuditoriaInterceptor` não gravar um registro duplicado com outro nome (`Identidade.CredencialIntegracao`).
- Ações: `Criado`, `Revogado` e `SegredoTrocado`.
- O `IAuditoria.Registrar` ganha um parâmetro opcional `empresaId`. Sem ele, continua gravando a empresa de quem fez. O `ReprovisionarProduto` passa a empresa da licença (hoje auditaria a licença do cliente com a empresa da Tarsys); `ReenvioOutbox` audita mensagem e destino, não empresa, e não muda.

**Atomicidade.** Criar, revogar e trocar o segredo são commands. Todos os contextos de banco, inclusive o do OpenIddict (`IdentidadeDbContext`), compartilham a conexão e a transação do command (`UnidadeDeTrabalho`, research R3 da 001). Uma falha no meio desfaz tudo e não sobra cliente órfão emitindo token. Um teste prova isso: uma falha forçada depois de criar o cliente não deixa o cliente no OpenIddict.

**Clientes de configuração.** O `ClientesOidcConfigurados` só cria e atualiza os clientes do `appsettings` e nunca apaga clientes que não conhece. Os clientes `int-*` sobrevivem às partidas da API, e um teste garante isso.

**Códigos de recusa.** A credencial recusada (revogada ou empresa desativada) responde `invalid_client`. O `client_id` desconhecido continua `invalid_client` pelo próprio OpenIddict. Os clientes de configuração mantêm o `unauthorized_client` de hoje, que os testes existentes cobrem.

**`tenant_id` no token de serviço.** Só o token da credencial de integração leva `tenant_id`. O de `crm-api` e `bot-api` continua sem, como diz o `token.md`.

### Consulta de auditoria

**Lista.** `GET /api/v1/auditoria`, só staff. Filtros opcionais:
- `empresaId`;
- `entidade`;
- `entidadeId` (junto com `entidade`);
- `usuarioId` (quem fez);
- `de` e `ate` (período em `OcorreuEm`, ISO 8601);
- `pagina` (a partir de 1);
- `tamanho` (padrão 50, máximo 100).

A lista sai ordenada por `OcorreuEm` decrescente. Cada item traz `id`, `ocorreuEm`, `empresaId`, `usuarioId`, `usuarioNome`, `entidade`, `entidadeId`, `acao` e `correlationId`, sem o antes e o depois, para a lista ficar leve. A resposta segue o formato paginado que o projeto já usa.

**Detalhe.** `GET /api/v1/auditoria/{id}` devolve o item com `antes`, `depois` e `ator` como JSON. Id inexistente → 404.

**Validações.** Retornam 400:
- `ate` antes de `de`;
- `tamanho` fora de 1–100;
- `entidadeId` sem `entidade`.

**Empresa do registro = empresa afetada (decisão do Lucas).** Hoje o `AuditoriaInterceptor` e o `IAuditoria` gravam em `EmpresaId` a empresa de quem fez (`tenant_id` do token). Para o staff, isso é a Tarsys, e o filtro por empresa não acharia o que o staff fez num cliente. A partir desta feature:

- O interceptor grava o `EmpresaId` da própria entidade alterada, quando ela tem essa propriedade (acesso, unidade, licença, fatura e afins).
- Para a entidade `Empresa`, grava o `Id` dela.
- Sem nenhum dos dois, mantém a empresa de quem fez.
- O `IAuditoria.Registrar` recebe a empresa afetada pelo novo parâmetro opcional.
- Quem fez continua em `UsuarioId` e `UsuarioNome`.
- Os registros antigos não são corrigidos, porque não dá para reconstruir o passado com segurança. O contrato e a tela avisam que, antes da 009, a empresa é a de quem fez.
- Um teste unitário do interceptor cobre os três casos.

**Sobre o `act`.** O roadmap pede filtrar por "quem fez (acesso, e `act` na sessão de suporte)". Na API do Backoffice, o staff age com o próprio acesso, e o `act` só existe nos tokens dos produtos. A coluna `Ator` hoje não é preenchida por nada no Backoffice. Por isso o filtro "quem fez" é só `usuarioId`. Se `Ator` estiver preenchido, o detalhe mostra.

### Documentação

- `docs/contratos/token.md`: o token da credencial de integração sai de "(feature 009)" para **[Definido na 009]**, com o exemplo das claims.
- Contrato OpenAPI das novas rotas do staff, seguindo o padrão de `produtos-api.openapi.yaml`, e o teste de contrato que conta as operações.
- Telas do front do staff: `docs/front/21-staff-credenciais-integracao.md` e `docs/front/22-staff-auditoria.md`, no formato das existentes.
- Roadmap: 009 marcada "Feita".

## Pronto quando

1. O staff cria a credencial do piloto para o produto `TARSYSBOT` e recebe o segredo uma vez. A listagem não mostra o segredo.
2. A troca do segredo por token devolve um token com `tenant_id` do piloto, `aud = TARSYSBOT` e escopo `tarsysbot.integracao`.
3. Depois de revogar, a troca é recusada com `invalid_client`.
4. Depois de trocar o segredo, o segredo antigo é recusado e o novo funciona.
5. Com a empresa desativada, a troca é recusada com `invalid_client`.
6. A consulta de auditoria, filtrada pela empresa do piloto e pelo staff que agiu, mostra a criação e a revogação da credencial, e o detalhe não contém o segredo.

## Minhas decisões, para revisar

- **Escopo `tarsysbot.integracao` derivado do código.** O roadmap citava `bot.integracao` só como exemplo.
- **Formato do `client_id` e tamanho do segredo.** `int-<produto>-<12 hex>` e 32 bytes em base64url.
- **Empresa desativada recusa na emissão, sem revogar.** Ao reativar, a credencial volta a funcionar.
- **Emissão não confere a licença do produto na empresa.** O roadmap pede só "credencial revogada ou empresa desativada". O produto chamado confere a própria licença ao receber o `tenant_id`.
- **Revogar duas vezes responde 204** e não muda nada.
- **Lista da auditoria sem antes e depois**, que ficam só no detalhe.
- **Filtro "quem fez" só por `usuarioId`.** Motivo na seção Sobre o `act`.
- **Credencial marcada `SemAuditoria`, com registros explícitos** `Criado`, `Revogado` e `SegredoTrocado`.
- **Recusas:** `invalid_client` para a credencial recusada, e `unauthorized_client` mantido para os clientes de configuração.

## Fica para quem constrói

- Nomes internos, a forma de cadastrar os escopos no OpenIddict (gerenciador de escopos) e a migration.
- O formato paginado e os testes, seguindo os precedentes do projeto (`StaffOutboxController` para a consulta em `comum`, `StaffProdutosController` para a API do staff).
