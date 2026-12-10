# 18 — Staff: preços, extras e mensalidade

Fontes: [spec 008, US1 e US2](../../specs/008-cobranca-e-gateway/spec.md), [contrato OpenAPI](../../specs/008-cobranca-e-gateway/contracts/cobranca-api.openapi.yaml), [data-model](../../specs/008-cobranca-e-gateway/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Planos: [16](16-staff-planos-e-modulos.md). Licenças: [12](12-staff-licencas.md). Faturas: [19](19-staff-faturas.md).

## Quando acontece

A mensalidade de cada licença é **o preço do plano + os extras** que a empresa usa além do plano. O staff mexe em três lugares:

1. **Preço do plano** (no detalhe do plano, [16](16-staff-planos-e-modulos.md)): `precoMensal` em centavos, ou vazio (sem preço).
2. **Catálogo de extras do produto** (menu do staff → Preços): quanto custa cada unidade de limite a mais (ex.: `MaxInstancias`, um número de WhatsApp a mais) e cada módulo ligado por exceção (ex.: `BOT.ATENDIMENTO`).
3. **Prévia da mensalidade** (na licença, [12](12-staff-licencas.md)): a conta de hoje, item a item, com os avisos.

Regras que a tela precisa conhecer:

- **Dinheiro é sempre inteiro em centavos** (`14990` = R$ 149,90). Mostre em reais com duas casas; envie em centavos.
- **Mudar preço não mexe em fatura já gerada**: vale para a próxima fatura de cada licença. Mostre isso no formulário.
- **Plano sem preço** (`precoMensal: null`) não gera fatura; a licença fica sem cobrança. Preço `0` também não gera fatura.
- **O catálogo de extras é substituído inteiro** a cada `PUT` (a lista que vai é a nova lista). Item fora do catálogo de limites ou dos módulos do produto, repetido ou com preço negativo → 400.
- **Extra sem preço no catálogo não é cobrado** e aparece como aviso `ExtraSemPreco` na prévia. Limite sem limite (sobrescrita ilimitada) com preço de extra aparece como `ExtraIlimitado` e também não é cobrado.
- **Licença Ativa com mensalidade > 0 exige CPF/CNPJ** na empresa: sem documento, criar ou ativar a licença dá 422 com `errors.documento` ([12](12-staff-licencas.md)). Ao ativar, nasce a **primeira fatura** (vencimento hoje + `cobranca.diasPrimeiroVencimento`, padrão 3 dias) e o dia de vencimento da licença passa a ser o dia da ativação.
- **Licenças antigas** (Ativas antes da 008) não têm ciclo: o staff liga a cobrança com **Iniciar cobrança**, escolhendo o primeiro vencimento.

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Preço do plano BOT_INICIAL
    F->>BO: GET /api/v1/planos/{id}
    BO-->>F: 200 { precoMensal, versao, ... }
    F->>BO: PUT /api/v1/planos/{id}/preco { precoMensal: 14990, versao }
    BO-->>F: 204 ou 409 CONFLITO (versão)
    S->>F: Catálogo de extras do TarsysBot
    F->>BO: GET /api/v1/produtos/TARSYSBOT/precos-extras
    BO-->>F: 200 { versao, itens }
    F->>BO: PUT /api/v1/produtos/TARSYSBOT/precos-extras { itens, versao }
    BO-->>F: 204, 400 VALIDACAO ou 409 CONFLITO
    S->>F: Prévia na licença
    F->>BO: GET /api/v1/licencas/{id}/mensalidade
    BO-->>F: 200 { itens, total, avisos, isenta, proximoVencimento }
    S->>F: Iniciar cobrança (licença antiga)
    F->>BO: POST /api/v1/licencas/{id}/cobranca/iniciar { primeiroVencimento }
    BO-->>F: 204, 409 ou 422
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Preço do plano | `sem-preco` / `com-preco` / `enviando` / `conflito-versao` | Campo em reais com placeholder "sem preço"; aviso fixo "Vale a partir da próxima fatura de cada licença." Em 409: "O plano foi alterado por outra pessoa. Recarregue." |
| Catálogo de extras | `lista` / `vazia` / `editando` / `conflito-versao` | Seletor de produto. Linhas: tipo (Limite ou Módulo), item (seletor com os limites do catálogo ou os módulos do produto), preço unitário em reais, remover. **Salvar** envia a lista inteira |
| Prévia | `carregado` / `isenta` / `sem-plano` | Tabela de itens (descrição, quantidade, unitário, total), total em destaque, próximo vencimento, selo "Isenta" quando `isenta`. Avisos em faixa amarela, um por linha (tabela abaixo) |
| Iniciar cobrança | `confirmar` / `enviando` / `erro` | Só para licença Ativa sem `proximoVencimento`. Campo de data (hoje ou depois). "A primeira fatura nasce na data de geração (vencimento − antecedência)." |

| Aviso (`codigo`) | Texto sugerido |
|---|---|
| `PlanoSemPreco` | "O plano {item} não tem preço: esta licença não gera fatura." |
| `ExtraSemPreco` | "{item} está acima do plano, mas não tem preço no catálogo: não é cobrado." |
| `ExtraIlimitado` | "{item} está sem limite nesta licença: o extra não é cobrado." |

## Endpoints

### `PUT /api/v1/planos/{id}/preco`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `precoMensal` | inteiro \| null | sim | ≥ 0, em centavos; `null` tira o preço | `14990` |
| `versao` | string | sim | a `versao` lida no detalhe do plano | `"48211"` |

Resposta **204**. O detalhe e a lista de planos ([16](16-staff-planos-e-modulos.md)) trazem `precoMensal`.

### `GET /api/v1/produtos/{produto}/precos-extras`

```json
{
  "versao": "3f9a1c07b2d4e815",
  "itens": [
    { "tipo": "Limite", "item": "MaxInstancias", "precoUnitario": 5990 },
    { "tipo": "Modulo", "item": "BOT.ATENDIMENTO", "precoUnitario": 3990 }
  ]
}
```

`versao` é um resumo do catálogo (muda quando qualquer item muda), não a coluna de concorrência do banco. Catálogo vazio: `itens: []`; o primeiro `PUT` pode ir sem versão.

### `PUT /api/v1/produtos/{produto}/precos-extras`

Mesmo formato do `GET`. `versao` é obrigatória quando o catálogo já tem itens (a que veio no `GET`). Resposta **204**. Erros por item vêm em `errors["itens[0].item"]`, `errors["itens[0].precoUnitario"]` etc.

### `GET /api/v1/licencas/{id}/mensalidade`

```json
{
  "itens": [
    { "tipo": "Plano", "descricao": "Plano BOT_INICIAL", "quantidade": 1, "precoUnitario": 14990, "total": 14990 },
    { "tipo": "Extra", "descricao": "Limite extra MaxInstancias", "quantidade": 1, "precoUnitario": 5990, "total": 5990 },
    { "tipo": "Extra", "descricao": "Módulo BOT.ATENDIMENTO", "quantidade": 1, "precoUnitario": 3990, "total": 3990 }
  ],
  "total": 24970,
  "avisos": [],
  "isenta": false,
  "proximoVencimento": "2027-01-10"
}
```

### `POST /api/v1/licencas/{id}/cobranca/iniciar`

Corpo `{ "primeiroVencimento": "2027-01-10" }` (obrigatório, hoje ou depois). Resposta **204**: grava o dia de vencimento e o próximo vencimento; a fatura nasce no processo diário, na data de geração.

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Preço negativo; `versao` inválida; produto fora da lista; item de extra fora do catálogo, repetido ou sem preço; `primeiroVencimento` ausente ou no passado | Mensagem embaixo do campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Plano ou licença não existe | "Não encontrado." e volta |
| 409 | `CONFLITO` | `versao` desatualizada (plano ou catálogo); iniciar cobrança em licença que não está Ativa ou já tem ciclo | Use o `detail`; em versão, **Recarregar** |
| 422 | `REGRA_NEGOCIO` | Iniciar cobrança com mensalidade zero, licença isenta ou empresa sem CPF/CNPJ (`errors.documento`) | Mostre o `detail`; em `errors.documento`, link para editar a empresa ([10](10-staff-empresas.md)) |

## Situação

- **[Definido na 008]** Preço do plano, catálogo de extras, prévia, ativação paga com primeira fatura e iniciar cobrança: implementados e testados.
- **[Em aberto]** Textos finais dos avisos da prévia (proposta acima).
