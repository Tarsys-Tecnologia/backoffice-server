# Feature Specification: Cadastro mínimo do staff

**Feature Branch**: `002-cadastro-minimo-staff`

**Created**: 2026-12-01

**Status**: Aprovada no G1 em 2026-12-01 (Lucas)

**Input**: User description: "Feature 002 do roadmap (docs/produto/roadmap-features.md): Empresa (código único e imutável, fuso), Unidade, ProdutoTarsys (seed BACKOFFICE, CRM, TARSYSBOT), Licença com status e validade (plano como texto), empresa TARSYS em seed, API do staff para essas entidades (visão §8.3), primeiro Administrador informado na criação da empresa, autorização provisória do staff por chave de ambiente só em desenvolvimento."

Legenda: **[Lucas]** = decidido pelo Lucas. **[Proposta]** = decisão do Claude, aceita até ser contestada. **[Builder]** = a critério de quem implementa.

## Contexto

O login único (003) precisa de empresas e unidades para existir: o `tenant_id` do token é o id da empresa e o acesso aponta para unidades (ADR-0008). Esta feature entrega o cadastro que a equipe da Tarsys (o staff) usa para registrar um cliente, as lojas dele e o que ele contratou, antes do login e antes do provisionamento nos produtos (004). Base técnica: a da feature 001 (pipeline, auditoria, contexto `gestao`).

## Clarifications

### Session 2026-12-01

- Q: Como fica o primeiro Administrador da empresa, já que o acesso e o convite são da 003? → A: Sai da 002 e entra na 003 ("definir administrador da empresa" no cadastro do staff). [Lucas] (FR-013)
- Q: A 002 já guarda e aplica o limite de unidades da licença (MaxUnidades)? → A: Não. Nenhum limite na 002; limites vêm com os planos na 007. [Lucas] (FR-019)
- Q: A chave provisória do staff vale só em Development/Testes ou também num ambiente online? → A: Também num ambiente de homologação online (Staging), para o outro sócio implementar o front do painel; nunca em Production. [Lucas] (FR-014)
- Q: Onde fica o ambiente de homologação online? → A: Render, plano gratuito, num workspace novo que o Lucas cria (ainda não criado em 01/12). [Lucas] (FR-021)

Quem usa: só o **staff da Tarsys**, pelo painel interno (front em outro projeto, dezembro [Lucas]). Clientes não usam nada desta feature.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cadastrar uma empresa com as unidades (Priority: P1)

O staff cadastra um cliente novo: código da empresa (o que as pessoas vão digitar no login), nome, nome fantasia, documento, contato responsável, fuso horário e as unidades (lojas). O código fica único e não muda depois.

**Why this priority**: sem empresa e unidade não há login (003) nem provisionamento (004). É a primeira coisa que o staff faz com o piloto.

**Independent Test**: criar a empresa do piloto com 2 unidades pela API e ler de volta; tentar criar outra com o mesmo código.

**Acceptance Scenarios**:

1. **Given** um código livre, **When** o staff cria a empresa com nome, fuso e ao menos uma unidade, **Then** a empresa nasce `Ativa`, com o código em maiúsculas, as unidades ativas, e tudo fica na auditoria.
2. **Given** um código já usado (em qualquer combinação de maiúsculas e minúsculas), **When** o staff tenta criar outra empresa com ele, **Then** recebe 409 `CODIGO_EMPRESA_DUPLICADO` e nada é gravado.
3. **Given** uma empresa criada, **When** o staff tenta mudar o código, **Then** o código não muda (o campo não existe na edição; código é imutável).
4. **Given** uma empresa sem nenhuma unidade no pedido, **When** o staff tenta criar, **Then** recebe 400 `VALIDACAO` (toda empresa tem ao menos uma unidade).
5. **Given** um fuso que não é um nome IANA válido, **When** o staff cria ou edita a empresa, **Then** recebe 400 `VALIDACAO`.

---

### User Story 2 - Registrar o que a empresa contratou (Priority: P1)

O staff registra a licença da empresa em cada produto (CRM, TarsysBot): plano (texto livre por enquanto), situação (`Trial`, `Ativa`, `Suspensa`, `Cancelada`), início e fim da validade. Uma empresa tem no máximo uma licença vigente por produto.

**Why this priority**: o "Pronto quando" da feature pede a licença `Trial` no CRM e no Bot para o piloto; a 003 usa a licença para deixar ou não entrar no produto.

**Independent Test**: registrar licença `Trial` no CRM e no Bot para a empresa do piloto, suspender, reativar e cancelar uma delas.

**Acceptance Scenarios**:

1. **Given** uma empresa sem licença no CRM, **When** o staff registra licença `Trial` de 01/12 a 31/01, **Then** a licença fica gravada e auditada.
2. **Given** uma licença não cancelada no CRM, **When** o staff tenta registrar outra no CRM, **Then** recebe 409 `CONFLITO` (uma licença vigente por produto).
3. **Given** uma licença `Ativa`, **When** o staff suspende, **Then** ela fica `Suspensa`; **When** reativa, volta a `Ativa`; **When** cancela, fica `Cancelada` e não volta mais.
4. **Given** `validaAte` anterior a `validaDe`, **When** o staff registra, **Then** recebe 400 `VALIDACAO`.
5. **Given** o produto `BACKOFFICE`, **When** o staff tenta registrar licença para ele, **Then** recebe 422 `REGRA_NEGOCIO` (o Backoffice não é vendido; só o staff entra nele).

---

### User Story 3 - Manter unidades e dados da empresa (Priority: P2)

O staff edita nome, nome fantasia, documento, contato, fuso e segmento da empresa; inclui, renomeia, desativa e reativa unidades.

**Why this priority**: o piloto vai abrir ou fechar lojas, mas não é necessário para o primeiro cadastro.

**Independent Test**: incluir uma terceira unidade, renomear e desativar uma delas.

**Acceptance Scenarios**:

1. **Given** uma empresa com 2 unidades, **When** o staff inclui a terceira, **Then** ela nasce ativa e fica auditada.
2. **Given** uma empresa com uma única unidade ativa, **When** o staff tenta desativá-la, **Then** recebe 422 `REGRA_NEGOCIO` (toda empresa tem ao menos uma unidade ativa).

---

### User Story 4 - Consultar empresas (Priority: P2)

O staff lista as empresas (com busca por código ou nome e filtro por situação) e abre uma empresa com unidades e licenças.

**Independent Test**: listar, buscar pelo código do piloto, abrir o detalhe.

**Acceptance Scenarios**:

1. **Given** várias empresas, **When** o staff busca por parte do nome ou do código, **Then** recebe a lista paginada com código, nome, situação e quantidade de unidades.
2. **Given** um id inexistente, **When** o staff abre o detalhe, **Then** recebe 404 `NAO_ENCONTRADO`.

---

### User Story 5 - Acesso provisório do staff em desenvolvimento e homologação (Priority: P1)

Enquanto o login (003) não existe, o staff chama a API com uma chave configurada no ambiente: na máquina de quem desenvolve e no ambiente de homologação online (Staging), onde o outro sócio implementa o front do painel. Em produção esse acesso não existe: sem a 003, a API do staff responde 401.

**Why this priority**: sem isso não há como testar nem usar a API antes da 003; e a chave nunca pode virar porta dos fundos em produção.

**Independent Test**: chamar a API com e sem a chave em Development e em Production.

**Acceptance Scenarios**:

1. **Given** o ambiente Development ou Staging com a chave configurada, **When** o staff chama a API com a chave certa, **Then** é atendido, e a auditoria registra "staff (chave provisória)".
2. **Given** chave errada ou ausente, **When** chama, **Then** recebe 401 `NAO_AUTORIZADO`.
3. **Given** o ambiente Production, **When** alguém chama com qualquer chave, **Then** recebe 401 `NAO_AUTORIZADO` (o esquema provisório nem é registrado fora de Development, Testes e Staging).

---

### User Story 6 - API de homologação online para o front do painel (Priority: P1)

O outro sócio implementa o front do painel do staff contra uma API de verdade, online, sem depender da máquina do Lucas. A API roda no Render (plano gratuito), em ambiente `Staging`, com banco próprio, HTTPS e a chave provisória do staff. Nunca guarda dado real de cliente.

**Why this priority**: o front do painel é entrega de dezembro [Lucas] e precisa da API online desde já.

**Independent Test**: a partir do navegador ou de um cliente HTTP fora da rede da Tarsys, chamar `/health/ready` e criar uma empresa com a chave.

**Acceptance Scenarios**:

1. **Given** o serviço publicado no Render a partir da branch combinada, **When** alguém chama `https://<servico>.onrender.com/health/ready`, **Then** recebe 200 (depois de "acordar", se estava dormindo).
2. **Given** a chave do staff de homologação, **When** o front cria e consulta empresas, **Then** funciona como em desenvolvimento, e as migrações do banco de homologação estão aplicadas.
3. **Given** chamada sem a chave, **When** chega à API do staff, **Then** recebe 401 `NAO_AUTORIZADO`.
4. **Given** a API de homologação, **When** o front chama de outra origem (o domínio do front), **Then** o CORS libera só as origens configuradas para Staging.

### Edge Cases

- Código da empresa com espaço, acento ou símbolo → 400 `VALIDACAO` (só letras e dígitos, 3 a 20).
- Código `TARSYS` → 409 `CODIGO_EMPRESA_DUPLICADO` (a empresa da Tarsys existe por seed).
- Duas requisições criando o mesmo código ao mesmo tempo → uma cria, a outra recebe 409 (índice único no banco, não só checagem antes).
- Edição concorrente da mesma empresa → 409 `CONFLITO` (concorrência otimista).
- Documento (CNPJ/CPF) é opcional no trial; quando informado, CPF numérico ou CNPJ numérico **ou alfanumérico** (formato em vigor desde julho de 2026), sem pontuação, com validação dos dígitos verificadores **[Proposta, ajustado no plano: research R6]**.
- Desativar empresa e provisionar produto não entram aqui (004): os endpoints não existem na 002.

## Requirements *(mandatory)*

### Functional Requirements

**Empresa e unidades (módulo Gestao)**

- **FR-001**: O staff MUST poder criar empresa com código, nome, nome fantasia (opcional), documento (opcional), contato responsável (nome, e-mail e telefone, opcionais), fuso (IANA, padrão `America/Araguaina`), segmento (texto, só para relatório) e ao menos uma unidade.
- **FR-002**: O código MUST ter de 3 a 20 letras e dígitos, ser guardado em maiúsculas, ser único sem diferenciar maiúsculas (índice único no banco) e nunca mudar depois de criado (ADR-0005).
- **FR-003**: A empresa nasce `Ativa`. Os estados `Ativa | Desativada` existem no modelo, mas a desativação entra na 004 **[Proposta]**.
- **FR-004**: O staff MUST poder editar os dados da empresa, exceto o código, com concorrência otimista.
- **FR-005**: O staff MUST poder incluir, renomear, desativar e reativar unidades; a empresa sempre tem ao menos uma unidade ativa.
- **FR-006**: `Segmento` nunca entra em regra (Art. I).

**Produtos e licenças**

- **FR-007**: `ProdutoTarsys` MUST existir por seed: `BACKOFFICE`, `CRM`, `TARSYSBOT`.
- **FR-008**: O staff MUST poder registrar licença por empresa e produto (`CRM` ou `TARSYSBOT`), com plano (texto), situação inicial `Trial` ou `Ativa`, `validaDe` e `validaAte` (opcional = sem fim).
- **FR-009**: No máximo uma licença não cancelada por empresa e produto (índice único parcial no banco).
- **FR-010**: Transições: `Trial → Ativa | Suspensa | Cancelada`; `Ativa → Suspensa | Cancelada`; `Suspensa → Ativa | Cancelada`; `Cancelada` é final. Transição inválida → 409 `CONFLITO`. `Trial → Ativa` por "ativar"; `Suspensa → Ativa` por "reativar"; o plano e a validade podem ser editados (prorrogar o trial) [Proposta, no plano: research R3].
- **FR-011**: Licença para `BACKOFFICE` → 422 `REGRA_NEGOCIO`.

**Empresa da Tarsys**

- **FR-012**: A empresa `TARSYS` (código `TARSYS`, uma unidade "Matriz") MUST existir por seed, sem licença de produto (ADR-0005).
- **FR-013**: O primeiro Administrador **não** entra na 002: o staff o define na 003, com a criação do acesso e o convite ("definir administrador da empresa" no cadastro do staff). A 002 fica só com o que é do módulo Gestao (Art. III). **[Lucas, 01/12]**

**Homologação online (Staging)**

- **FR-020**: A API MUST ter um `Dockerfile` (imagem de runtime do .NET 10, usuário não root, porta pela variável `PORT`) usado pelo Render e, depois, pela VPS. **[Proposta]**
- **FR-021**: O ambiente de homologação MUST rodar no **Render, plano gratuito** **[Lucas, 01/12]**, num workspace que o Lucas cria **[Lucas]**: um web service (`ASPNETCORE_ENVIRONMENT=Staging`) e um Postgres. Limites aceitos: a API dorme sem uso e o Postgres gratuito expira (recriar ou passar a pago). Segredos (connection string, chave do staff) só em variáveis de ambiente do Render.
- **FR-022**: Em Staging, as migrações MUST ser aplicadas ao iniciar (`Banco:AplicarMigracoesAoIniciar=true`), e o CORS MUST liberar só as origens do front de homologação (configuração).
- **FR-023**: Staging nunca recebe dado real de cliente; e-mail fica desligado ou apontado para um SMTP de teste. **[Proposta]**
- **FR-024**: A hospedagem do staging fora da VPS é exceção à stack da constituição e MUST ser registrada em ADR. **[Proposta]**

**Acesso e API**

- **FR-014**: Todos os endpoints desta feature MUST exigir o staff. Até a 003, pela chave provisória do header `X-Chave-Staff` (valor em secret de ambiente, comparado em tempo constante, nunca em log) **[Proposta]**, aceita **só** nos ambientes Development, Testes e **Staging** (homologação online para o front do painel, sem dado real de cliente, só HTTPS) **[Lucas, 01/12]**. Em Production o esquema provisório não é registrado e a API responde 401 até a 003.
- **FR-015**: A API MUST ficar sob `/api/v1/empresas`, `/api/v1/empresas/{id}/unidades`, `/api/v1/empresas/{id}/licencas`, `/api/v1/licencas/{id}` (editar plano e validade), `/api/v1/licencas/{id}/ativar|suspender|reativar|cancelar` e `/api/v1/produtos` (visão §8.3), com Controllers + CQRS (Art. V).
- **FR-016**: Endpoints marcados `[AdministrativeAccess]`: sem filtro por empresa, toda ação auditada (Art. II).
- **FR-017**: Listagem MUST ser paginada (padrão 20, máximo 100) com busca por código ou nome e filtro por situação.
- **FR-018**: Erros do catálogo: `VALIDACAO`, `NAO_AUTORIZADO`, `NAO_ENCONTRADO`, `CONFLITO`, `CODIGO_EMPRESA_DUPLICADO`, `REGRA_NEGOCIO`.
- **FR-019**: Nenhum limite comercial na 002 (`MaxUnidades`, `MaxUsuarios`): limites vêm com os planos, na 007; até lá, sem limite. **[Lucas, 01/12]**

### Key Entities

- **Empresa** (`gestao`): Id (= `TenantId` dos produtos), Codigo, Nome, NomeFantasia, Documento, ContatoResponsavel (nome, e-mail, telefone), FusoHorario, Segmento, Status, CriadoEm, versão (concorrência).
- **Unidade** (`gestao`): Id (o mesmo id que os produtos vão usar), EmpresaId, Nome, Ativa.
- **ProdutoTarsys** (`gestao`): Codigo (`BACKOFFICE`, `CRM`, `TARSYSBOT`), Nome.
- **Licenca** (`gestao`): Id, EmpresaId, Produto, Plano (texto), Status, ValidaDe, ValidaAte, versão.

## Backoffice Tarsys — Impacto na plataforma *(mandatory)*

- **Feature do roadmap**: [002 — Cadastro mínimo do staff](../../docs/produto/roadmap-features.md)
- **Módulo(s) afetado(s)**: Gestao. Nada cruza para Identidade (o primeiro Administrador fica para a 003).
- **Quem usa**: staff Tarsys (painel interno).
- **Parâmetros novos**: nenhum.
- **Contratos com os produtos** (`docs/contratos/`): nenhum evento novo (o provisionamento é da 004). `CODIGO_EMPRESA_DUPLICADO` já está no catálogo. Avisar CRM e Bot: não.
- **Impacto em outras empresas**: nenhum; cadastro administrativo.
- **Serve para todos os clientes e produtos?** Sim (Art. I).
- **Segurança e LGPD**: dados da empresa e do contato responsável (nome, e-mail, telefone) e documento (CNPJ/CPF); nada disso em log. A chave provisória do staff só em secret de ambiente, nunca em log, e inexistente em produção. Toda ação auditada.

## Fluxos para o front *(mandatory)*

O painel interno do staff (front, dezembro [Lucas]) usa esta API. Arquivos novos em `docs/front/`, no nível de detalhe do Art. VII:

| Fluxo | Arquivo em `docs/front/` | Novo ou alterado | O que muda para o front |
|---|---|---|---|
| Staff: empresas (listar, criar com unidades, editar) | `10-staff-empresas.md` | novo | Endpoints, schemas, erros, telas de lista, criação e edição |
| Staff: unidades | `11-staff-unidades.md` | novo | Incluir, renomear, desativar, reativar |
| Staff: licenças | `12-staff-licencas.md` | novo | Registrar, suspender, reativar, cancelar; máquina de estados |
| Acesso do staff em desenvolvimento e homologação | `00-referencia-comum.md` | alterado | Header `X-Chave-Staff` em desenvolvimento e Staging, trocado pelo login na 003; endereço da API de homologação |

- **Detalhes ainda abertos para o front**: o login do staff e o fluxo "definir administrador da empresa" (ambos na 003).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O staff cadastra a empresa do piloto com as lojas como unidades e licença `Trial` no CRM e no Bot só pela API, em teste automatizado de ponta a ponta.
- **SC-002**: Código duplicado (inclusive em requisições simultâneas) nunca cria duas empresas; a segunda recebe `CODIGO_EMPRESA_DUPLICADO`.
- **SC-003**: Em Production, nenhuma chamada à API do staff é atendida sem o login da 003 (teste automatizado).
- **SC-004**: Toda criação e alteração de empresa, unidade e licença aparece na auditoria com antes e depois.
- **SC-006**: O outro sócio consegue chamar a API de homologação online, com a chave, sem acesso à máquina do Lucas.
- **SC-005**: Os três arquivos de fluxo em `docs/front/` permitem ao front montar as telas sem consultar o código.

## Assumptions

- Base da 001 já implementada (pipeline, auditoria, `GestaoDbContext`, testes com Testcontainers).
- Os ids de `Empresa` e `Unidade` são UUID v7 gerados pelo Backoffice e serão os mesmos nos produtos (ADR-0008).
- Plano é texto livre até a 007; limites e módulos por plano não entram aqui (FR-019).
- Contato responsável é dado de contato comercial, não um acesso.
