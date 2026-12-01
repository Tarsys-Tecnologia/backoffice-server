# 10 — Staff: empresas clientes

Fontes: [spec 002](../../specs/002-cadastro-minimo-staff/spec.md), [contrato OpenAPI](../../specs/002-cadastro-minimo-staff/contracts/staff-api.openapi.yaml), [data-model](../../specs/002-cadastro-minimo-staff/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros).

> Esta página cresce a cada história da spec 002. Hoje cobre **criar empresa** (US1). Edição e unidades (US3) e consulta (US4) entram aqui quando forem implementadas. Licenças estão em [12 — Staff: licenças](12-staff-licencas.md).

## Quando acontece

Alguém do staff da Tarsys cadastra um cliente novo: a empresa (o "tenant") e as unidades dela (lojas, filiais). Sem empresa não há licença, acesso nem login nos produtos.

Até a spec 003 não existe login do staff: o front manda o header `X-Chave-Staff` em toda chamada ([00 §2.1](00-referencia-comum.md)). Só funciona em desenvolvimento e homologação; em produção a API responde 401.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Nova empresa
    F->>F: valida campos (mesmas regras da API)
    F->>BO: POST /api/v1/empresas (X-Chave-Staff)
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

## Endpoint

### `POST /api/v1/empresas`

Headers: `X-Chave-Staff: <chave>`, `Content-Type: application/json`.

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
| 400 | `VALIDACAO` | Campo fora das regras acima; `errors` traz a lista por campo (ex.: `"Unidades"`, `"FusoHorario"`, `"Documento"`) | Mensagem embaixo de cada campo |
| 401 | `NAO_AUTORIZADO` | Sem `X-Chave-Staff`, chave errada, ou ambiente de produção | Faixa no topo; não tente de novo automaticamente |
| 409 | `CODIGO_EMPRESA_DUPLICADO` | Já existe empresa com o código (inclusive em outra caixa, ou `TARSYS`). Vale também quando duas pessoas salvam o mesmo código ao mesmo tempo: só uma ganha | Erro no campo **Código**: "Este código já está em uso." |
| 409 | `CONFLITO` | Duas unidades com o mesmo nome | Erro na lista de unidades |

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

## Dados que já existem

- Produtos: `BACKOFFICE` (não licenciável), `CRM` e `TARSYSBOT`.
- Empresa `TARSYS` (Tarsys Tecnologia) com a unidade "Matriz": é a empresa do staff. Não aparece como cliente para venda de licença.

## Situação

- **[Definido]** `POST /api/v1/empresas`: implementado e testado na spec 002 (US1).
- **[Spec 003]** O header `X-Chave-Staff` sai quando o staff passar a entrar pelo login (cliente OIDC `backoffice-web`).
