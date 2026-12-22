# 10 — Staff: empresas clientes

Fontes: [spec 002](../../specs/002-cadastro-minimo-staff/spec.md), [contrato OpenAPI](../../specs/002-cadastro-minimo-staff/contracts/staff-api.openapi.yaml), [data-model](../../specs/002-cadastro-minimo-staff/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros).

> Esta página cresce a cada história da spec 002. Cobre **criar** (US1), **editar** (US3) e **consultar** (US4). Unidades estão em [11 — Staff: unidades](11-staff-unidades.md). Licenças estão em [12 — Staff: licenças](12-staff-licencas.md).

## Quando acontece

Alguém do staff da Tarsys cadastra um cliente novo: a empresa (o "tenant") e as unidades dela (lojas, filiais). Sem empresa não há licença, acesso nem login nos produtos.

Autenticação ([00 §2.1](00-referencia-comum.md)): o painel entra pelo login (fluxo 01, `client_id=backoffice-web`, com o código do e-mail) e manda `Authorization: Bearer <token>`. Fora de produção, e só até o painel do staff ter login, ainda vale o header `X-Chave-Staff`. Depois de criar a empresa, o próximo passo é **definir o administrador** dela ([13 — Staff: acessos](13-staff-acessos.md)).

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Nova empresa
    F->>F: valida campos (mesmas regras da API)
    F->>BO: POST /api/v1/empresas (Bearer do staff)
    alt criada
        BO-->>F: 201 { id } + Location
        F->>S: abre a empresa criada
    else código já existe
        BO-->>F: 409 CODIGO_EMPRESA_DUPLICADO
        F->>S: erro no campo "Código"
    else campos inválidos
        BO-->>F: 400 VALIDACAO + errors
        F->>S: erro em cada campo
    end
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Formulário | `editando` | Código, nome, nome fantasia, CPF/CNPJ, contato (nome, e-mail, telefone), fuso horário (padrão America/Araguaina), segmento, lista de unidades (começa com uma linha "Matriz"; botões **Adicionar unidade** e remover, mínimo 1) |
| Formulário | `enviando` | Botão **Salvar** desabilitado com indicador; evita duplo clique |
| Formulário | `erro-campos` | Mensagem embaixo de cada campo com erro (`errors` do 400 ou 409 do código) |
| Formulário | `erro-geral` | Faixa no topo: 401 ("Chave do staff inválida ou ausente"), 5xx ("Não foi possível salvar. Tente de novo.") com o `correlationId` |
| Criada | `sucesso` | Vai para o detalhe da empresa (`Location`); aviso "Empresa EXEMPLO criada." |

Mostre o código em maiúsculas enquanto a pessoa digita: a API grava assim e ele aparece na tela de login dos clientes.

## Criar empresa

### `POST /api/v1/empresas`

Headers: `Authorization: Bearer <token do staff>` (ou `X-Chave-Staff` fora de produção, até o painel do staff ter login), `Content-Type: application/json`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `codigo` | string | sim | `^[A-Za-z0-9]{3,20}$` (sem espaço, acento ou símbolo). Gravado em maiúsculas. Único sem diferenciar maiúsculas; `TARSYS` é reservado (empresa da Tarsys) | `"exemplo"` → `EXEMPLO` |
| `nome` | string | sim | 1 a 150 caracteres | `"Depósito Exemplo Ltda"` |
| `nomeFantasia` | string \| null | não | até 150 | `"Depósito Exemplo"` |
| `documento` | string \| null | não | Só caracteres, sem pontuação. CPF: 11 dígitos. CNPJ: 14 caracteres, numérico ou **alfanumérico** (12 letras/dígitos + 2 dígitos verificadores, IN RFB 2.229/2024). Dígitos verificadores conferidos | `"11222333000181"`, `"12ABC34501DE35"` |
| `contato.nome` | string \| null | não | até 150 | `"Maria"` |
| `contato.email` | string \| null | não | e-mail válido, até 254 | `"maria@exemplo.com.br"` |
| `contato.telefone` | string \| null | não | `^\+?[0-9]{10,19}$` (só dígitos, `+` opcional) | `"+5563999990000"` |
| `fusoHorario` | string | não | Id IANA (`America/Sao_Paulo`, `UTC`); padrão `America/Araguaina`. Id do Windows é recusado | `"America/Araguaina"` |
| `segmento` | string \| null | não | até 100 | `"Materiais de construção"` |
| `unidades[]` | `{ nome: string }` | sim | Pelo menos 1. `nome` de 1 a 100; não pode repetir na empresa (sem diferenciar maiúsculas) | `[{ "nome": "Matriz" }]` |

```json
{
  "codigo": "exemplo",
  "nome": "Depósito Exemplo Ltda",
  "documento": "12ABC34501DE35",
  "contato": { "nome": "Maria", "email": "maria@exemplo.com.br", "telefone": "+5563999990000" },
  "fusoHorario": "America/Araguaina",
  "unidades": [{ "nome": "Loja Centro" }, { "nome": "Loja Norte" }]
}
```

Resposta **201** com `Location: /api/v1/empresas/{id}` e:

```json
{ "id": "0193a1b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b" }
```

A empresa nasce `Ativa`, com todas as unidades ativas e **sem licença** (licenças entram na US2). Tudo fica na auditoria com o autor "staff (chave provisória)".

### Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Campo fora das regras acima; `errors` traz a lista por campo em camelCase, como no JSON (ex.: `"unidades"`, `"unidades[0]"`, `"fusoHorario"`, `"documento"`, `"contato.email"`) | Mensagem embaixo de cada campo |
| 401 | `NAO_AUTORIZADO` | Sem token (ou chave), token vencido, chave errada, ou chave em produção | Voltar ao login do painel; não tente de novo automaticamente |
| 403 | `PROIBIDO` | Token que não é do staff (outro cliente ou outro cargo) | "Sem permissão." |
| 409 | `CODIGO_EMPRESA_DUPLICADO` | Já existe empresa com o código (inclusive em outra caixa, ou `TARSYS`). Vale também quando duas pessoas salvam o mesmo código ao mesmo tempo: só uma ganha | Erro no campo **Código**: "Este código já está em uso." |
| 400 | `VALIDACAO` | Duas unidades com o mesmo nome no pedido (sem diferenciar maiúsculas): `errors.unidades` | Erro na lista de unidades |

```json
{
  "type": "https://tarsys.com.br/erros/CODIGO_EMPRESA_DUPLICADO",
  "title": "Código da empresa já existe",
  "status": 409,
  "code": "CODIGO_EMPRESA_DUPLICADO",
  "detail": "Já existe uma empresa com o código EXEMPLO.",
  "instance": "/api/v1/empresas",
  "correlationId": "01a231c6d18978d5ad202281f6e177b4"
}
```

## Editar empresa

Abre do detalhe da empresa (botão **Editar**). Unidades têm a página própria: [11 — Staff: unidades](11-staff-unidades.md).

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    F->>BO: GET /api/v1/empresas/{id}
    BO-->>F: 200 (dados + versao)
    S->>F: altera e salva
    F->>BO: PUT /api/v1/empresas/{id} (com a versao lida)
    alt salva
        BO-->>F: 204
        F->>BO: GET /api/v1/empresas/{id} (versao nova)
    else outra pessoa salvou antes
        BO-->>F: 409 CONFLITO
        F->>S: "Alterada por outra pessoa. Recarregue."
    end
```

### Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Formulário de edição | `editando` | Mesmos campos da criação, **sem unidades**. O código aparece só para leitura (não muda nunca) |
| Formulário de edição | `enviando` / `erro-campos` | Como na criação |
| Formulário de edição | `conflito-versao` | "Esta empresa foi alterada por outra pessoa. Recarregue para ver a versão atual." com **Recarregar** (descarta o que foi digitado, depois de confirmar) |

### `PUT /api/v1/empresas/{id}`

O corpo **substitui** todos os campos editáveis: mande todos, inclusive os que não mudaram. Campo opcional ausente ou `null` apaga o valor (ex.: `segmento: null`).

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `nome` | string | sim | 1 a 150 |
| `nomeFantasia` | string \| null | não | até 150 |
| `documento` | string \| null | não | Como na criação (CPF, CNPJ numérico ou alfanumérico) |
| `contato` | `{ nome, email, telefone }` \| null | não | Como na criação |
| `fusoHorario` | string | sim | Id IANA (vazio vira `America/Araguaina`) |
| `segmento` | string \| null | não | até 100 |
| `versao` | string | sim | A `versao` do detalhe (`GET /api/v1/empresas/{id}`) |

`codigo` no corpo é ignorado.

```json
{
  "nome": "Depósito Exemplo Ltda", "nomeFantasia": "Depósito Exemplo", "documento": "12ABC34501DE35",
  "contato": { "nome": "Maria", "email": "maria@exemplo.com.br", "telefone": "+5563999990000" },
  "fusoHorario": "America/Araguaina", "segmento": "Materiais de construção", "versao": "1233"
}
```

Resposta **204**. Entra na auditoria com o antes e o depois.

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Campo fora das regras ou `versao` não numérica | Mensagem embaixo do campo |
| 401 | `NAO_AUTORIZADO` | Chave ausente ou errada, ou produção | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Empresa não existe | "Empresa não encontrada." e volta para a lista |
| 409 | `CONFLITO` | `versao` desatualizada | Estado `conflito-versao` |

## Desativar e reativar a empresa

A empresa parou de pagar ou encerrou o contrato: o staff a desativa e ninguém dela entra mais. Se voltar, o staff reativa e as pessoas entram de novo com os mesmos acessos, cargos e senhas.

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    participant P as CRM / Bot
    S->>F: detalhe da empresa → "Desativar empresa"
    F->>F: modal de confirmação
    S->>F: confirma
    F->>BO: POST /api/v1/empresas/{id}/desativar
    BO->>BO: situação Desativada, sessões e refresh tokens de todos os acessos revogados
    BO-->>P: ConfiguracaoTenantAlterada (cada produto licenciado)
    P->>BO: relê a configuração: empresa.ativa = false → recusa o tenant (401)
    BO-->>F: 204
    F->>BO: GET /api/v1/empresas/{id} (recarrega o detalhe)
```

### Estados da tela

| Estado | O que aparece |
|---|---|
| `ativa` | No detalhe, botão **Desativar empresa** (vermelho). Não aparece para a empresa `TARSYS` |
| `confirmando-desativacao` | Modal: "Desativar {nome}? Todas as pessoas da empresa saem do CRM e do Bot na hora e não conseguem mais entrar. Os dados ficam guardados." Botões **Cancelar** e **Desativar** |
| `desativada` | Selo `Desativada` no topo; botão **Reativar empresa**. Botões de registrar licença, incluir unidade e criar acesso ficam escondidos (a API recusa com 422); editar dados e consultar continuam |
| `confirmando-reativacao` | Modal: "Reativar {nome}? As pessoas voltam a entrar com os mesmos acessos." Botões **Cancelar** e **Reativar** |
| `salvando` | Botão do modal com indicador; os dois botões desabilitados |

### `POST /api/v1/empresas/{id}/desativar` · `POST /api/v1/empresas/{id}/reativar`

Sem corpo. Resposta **204**. Entra na auditoria (situação antes e depois).

- **Desativar:** encerra as sessões de login e revoga os refresh tokens de todos os acessos da empresa; quem estava no CRM ou no Bot é derrubado (o produto passa a responder 401, fluxo 07) e o login responde `CREDENCIAIS_INVALIDAS`, a mesma resposta de senha errada (fluxo 02). Cada produto com licença não cancelada é avisado; não vai `AcessoRevogado` por pessoa.
- **Reativar:** volta a `Ativa` e avisa os produtos. Ninguém é logado de volta: cada pessoa entra de novo.

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 401 | `NAO_AUTORIZADO` | Sem token/chave, ou token vencido | Voltar ao login do painel |
| 404 | `NAO_ENCONTRADO` | Empresa não existe | "Empresa não encontrada." e volta para a lista |
| 422 | `REGRA_NEGOCIO` | Já está na situação pedida (desativar uma desativada, reativar uma ativa); desativar a empresa `TARSYS` | Usar o `detail` e recarregar o detalhe |

Na empresa desativada, `POST .../licencas`, `POST .../unidades` e `POST .../acessos` respondem **422** `REGRA_NEGOCIO` ("A empresa está desativada. Reative antes de ...").

## Consultar empresas (lista e detalhe)

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: abre "Empresas"
    F->>BO: GET /api/v1/empresas?busca=&status=&pagina=1&tamanhoPagina=20
    BO-->>F: 200 { itens, total, pagina, tamanhoPagina }
    S->>F: abre uma empresa
    F->>BO: GET /api/v1/empresas/{id}
    BO-->>F: 200 detalhe (unidades, licenças, versao) ou 404
    F->>BO: GET /api/v1/produtos (uma vez, para os seletores)
```

### Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `carregando` / `vazia` / `lista` / `erro` | Tabela: código, nome (e nome fantasia embaixo, menor), situação (`Ativa` / `Desativada`), unidades ativas. Campo de busca (código ou parte do nome; espere ~300 ms depois da última tecla), filtro de situação, paginação. Botão **Nova empresa** |
| Lista | `vazia` com busca | "Nenhuma empresa encontrada para “{busca}”." com botão **Limpar busca** |
| Detalhe | `carregando` / `detalhe` / `nao-encontrada` | Dados da empresa, unidades (ativas e inativas, inativas em cinza) e licenças ([12](12-staff-licencas.md)). Em 404: "Empresa não encontrada." e volta para a lista |

Guarde a `versao` da empresa e de cada licença: ela vai de volta nas edições (`PUT`). Depois de qualquer alteração, recarregue o detalhe para pegar a `versao` nova.

### `GET /api/v1/empresas`

| Parâmetro (query) | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `busca` | string | não | até 150. Parte do código ou do nome, sem diferenciar maiúsculas. `%` e `_` valem como texto | `exemplo` |
| `status` | string | não | `Ativa` ou `Desativada` | `Ativa` |
| `pagina` | int | não | ≥ 1, padrão 1 | `1` |
| `tamanhoPagina` | int | não | 1 a 100, padrão 20 | `20` |

Ordenada por nome. Resposta **200**:

| Campo | Tipo | Descrição |
|---|---|---|
| `itens[].id` | uuid | |
| `itens[].codigo` | string | Em maiúsculas |
| `itens[].nome` | string | |
| `itens[].nomeFantasia` | string \| null | |
| `itens[].status` | `Ativa` \| `Desativada` | |
| `itens[].unidadesAtivas` | int | |
| `total` | int | Total com os filtros, para a paginação |
| `pagina` | int | |
| `tamanhoPagina` | int | |

```json
{
  "itens": [
    { "id": "0193a1b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b", "codigo": "EXEMPLO", "nome": "Depósito Exemplo Ltda",
      "nomeFantasia": "Depósito Exemplo", "status": "Ativa", "unidadesAtivas": 2 }
  ],
  "total": 1, "pagina": 1, "tamanhoPagina": 20
}
```

Erros: 400 `VALIDACAO` (parâmetro fora da tabela), 401 `NAO_AUTORIZADO`.

### `GET /api/v1/empresas/{id}`

Resposta **200**:

| Campo | Tipo | Descrição |
|---|---|---|
| `id`, `codigo`, `nome` | uuid, string, string | |
| `nomeFantasia`, `documento`, `segmento` | string \| null | `documento` sem pontuação (formate na tela: CPF `000.000.000-00`, CNPJ `00.000.000/0000-00`, alfanumérico também) |
| `contato` | `{ nome, email, telefone }` | Sempre presente; campos podem ser `null` |
| `fusoHorario` | string | Id IANA |
| `status` | `Ativa` \| `Desativada` | |
| `criadaEm` | date-time | |
| `unidades[]` | `{ id, nome, ativa }` | Na ordem em que foram criadas |
| `licencas[]` | `{ id, produto, plano, planoId, planoNome, limites, limitesEfetivos, status, validaDe, validaAte, versao }` | Inclui as canceladas (histórico); por produto, a mais nova primeiro. `plano` = código do catálogo; limites no [12](12-staff-licencas.md) **[007]** |
| `versao` | string | Concorrência da empresa (mandar no `PUT /api/v1/empresas/{id}`) |

```json
{
  "id": "0193a1b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b", "codigo": "EXEMPLO", "nome": "Depósito Exemplo Ltda",
  "nomeFantasia": "Depósito Exemplo", "documento": "12ABC34501DE35",
  "contato": { "nome": "Maria", "email": "maria@exemplo.com.br", "telefone": "+5563999990000" },
  "fusoHorario": "America/Araguaina", "segmento": null, "status": "Ativa", "criadaEm": "2026-12-01T13:24:03Z",
  "unidades": [ { "id": "0193a1b2-...", "nome": "Loja Centro", "ativa": true } ],
  "licencas": [ { "id": "0193a1c4-...", "produto": "CRM", "plano": "PILOTO", "planoId": "0193c0a1-...", "planoNome": "Piloto",
                  "limites": {}, "limitesEfetivos": { "MaxUsuarios": 10 }, "status": "Trial",
                  "validaDe": "2026-12-01T03:00:00Z", "validaAte": null, "versao": "1234" } ],
  "versao": "1233"
}
```

Erros: 404 `NAO_ENCONTRADO`, 401 `NAO_AUTORIZADO`. As datas voltam em UTC; mostre no `fusoHorario` da empresa.

### `GET /api/v1/produtos`

Resposta **200**: lista do catálogo, por código: `[{ "codigo": "BACKOFFICE", "nome": "Backoffice", "licenciavel": false, "prefixoModulo": "BACKOFFICE." }, { "codigo": "CRM", ..., "licenciavel": true, "prefixoModulo": "CRM." }, ...]`. Produto novo aparece aqui sem mudar o front. Use só os `licenciavel: true` no seletor de produto da licença.

### `POST /api/v1/produtos` **[Definido na 010]**

Cadastra um produto de cliente (lançar um produto novo não exige publicar o Backoffice). Corpo: `{ "codigo": "AGRO", "nome": "Tarsys Agro", "prefixoModulo": "AGRO." }`. O `codigo` tem 2 a 20 caracteres (`A-Z`, `0-9`, `_`, começando por letra) e o `prefixoModulo` termina com ponto (ex.: `AGRO.`). Nenhum dos dois muda depois de criado, e não existe exclusão.

Resposta **201** `{ "codigo": "AGRO" }`. Erros: 400 `VALIDACAO` (campos em `errors`), 409 `CONFLITO` (código ou prefixo já usado). `PATCH /api/v1/produtos/{codigo}` com `{ "nome": "..." }` renomeia (204).

### `POST /api/v1/produtos/{produto}/modulos` **[Definido na 010]**

Cadastra um módulo do produto. Corpo: `{ "codigo": "AGRO.CORE", "nome": "Núcleo", "ordem": 1 }`; o código começa com o `prefixoModulo` do produto. Crie pelo menos o `<PREFIXO>CORE`: todo plano precisa dele. O módulo novo não entra sozinho em nenhum plano.

Resposta **201** `{ "codigo": "AGRO.CORE" }`. Erros: 404 `NAO_ENCONTRADO` (produto), 409 `CONFLITO` (código ou ordem já usados no produto), 422 `REGRA_NEGOCIO` (produto não licenciável, como o `BACKOFFICE`), 400 `VALIDACAO`. `PATCH /api/v1/produtos/{produto}/modulos/{codigo}` com `{ "nome": "...", "ordem": 2 }` edita (204). A listagem continua em `GET /api/v1/produtos/{produto}/modulos` ([16](16-staff-planos-e-modulos.md)). Contrato completo: [produtos-api.openapi.yaml](../contratos/produtos-api.openapi.yaml).

## Dados que já existem

- Produtos do seed: `BACKOFFICE` (não licenciável), `CRM` e `TARSYSBOT`. Os demais vêm do cadastro acima.
- Empresa `TARSYS` (Tarsys Tecnologia) com a unidade "Matriz": é a empresa do staff. Não aparece como cliente para venda de licença.

## Atalhos no detalhe da empresa **[Definido na 007]**

| Atalho | Abre | Chamada |
|---|---|---|
| **Módulos** (por produto licenciado) | Módulos efetivos com a origem e as exceções ([16](16-staff-planos-e-modulos.md)) | `GET /api/v1/empresas/{id}/modulos?produto=` |
| **Parâmetros** (por produto, mais `BACKOFFICE` para os `auth.*`) | Valor resolvido e origem; definir ou remover o valor da empresa ([17](17-staff-parametros.md)) | `GET /api/v1/empresas/{id}/parametros?produto=` |
| **Plano** (na linha da licença) | Detalhe do plano ([16](16-staff-planos-e-modulos.md)) | `GET /api/v1/planos/{planoId}` |

## Situação

- **[Definido]** `POST /api/v1/empresas`: implementado e testado na spec 002 (US1).
- **[Definido]** `GET /api/v1/empresas`, `GET /api/v1/empresas/{id}` e `GET /api/v1/produtos`: implementados e testados na spec 002 (US4).
- **[Definido]** `PUT /api/v1/empresas/{id}`: implementado e testado na spec 002 (US3).
- **[Definido na 004]** Salvar a edição avisa cada produto com licença não cancelada (`ConfiguracaoTenantAlterada`, US4): o CRM e o Bot passam a mostrar os dados novos em segundos. Nada muda na tela nem nas respostas.
- **[Definido na 004]** Desativar e reativar a empresa (US5): implementados e testados; sessões de todos os acessos caem na hora, os produtos recusam o tenant e licença, unidade e acesso novos ficam bloqueados até reativar.
- **[Definido na 003]** O staff entra pelo login (cliente `backoffice-web`); o header `X-Chave-Staff` vale só fora de produção e sai quando o painel do staff tiver login (adiado na 005, Q1). Definir o administrador e os demais acessos: fluxo 13.
