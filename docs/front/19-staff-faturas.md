# 19 — Staff: faturas, baixa e isenção

Fontes: [spec 008, US4 e US5](../../specs/008-cobranca-e-gateway/spec.md), [contrato OpenAPI](../../specs/008-cobranca-e-gateway/contracts/cobranca-api.openapi.yaml), [data-model](../../specs/008-cobranca-e-gateway/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Preços e mensalidade: [18](18-staff-precos-e-extras.md). Licenças: [12](12-staff-licencas.md). O que o cliente vê: [20](20-minha-empresa-faturas.md).

## Quando acontece

Cada licença paga gera uma **fatura por ciclo mensal**. O processo diário do Backoffice faz sozinho:

1. **Gera** a fatura `cobranca.antecedenciaDias` dias antes do vencimento (padrão 5) e manda o e-mail "fatura disponível" aos Administradores da empresa.
2. **Marca `Vencida`** no dia seguinte ao vencimento (no fuso da empresa) e manda lembretes em D+1 e D+`cobranca.lembreteDias` (padrão 3).
3. **Suspende a licença** quando a fatura passa `cobranca.toleranciaDias` (padrão 7) vencida: motivo `Inadimplencia`, o produto é avisado e a configuração mostra `Suspensa`.
4. **Reativa sozinho** quando a fatura é paga e não há outra vencida (Pix pelo cliente ou baixa do staff). Suspensão feita pelo staff (`MotivoSuspensao = Staff`) nunca volta sozinha.
5. **Concilia** com o Mercado Pago o que foi pago e não avisado.

O staff acompanha e corrige pela tela de faturas: **dar baixa** (pago fora do Pix), **prorrogar** o vencimento, **cancelar** e **isentar** a licença (não gera fatura enquanto vale).

Regras que a tela precisa conhecer:

- **Dinheiro em centavos** (`14990` = R$ 149,90).
- **A fatura é congelada**: itens e total não mudam depois de gerada, mesmo que o preço mude.
- **`Paga` e `Cancelada` são finais**: nenhuma ação vale nelas (409). Esconda os botões.
- **`conferir: true`** = o Mercado Pago avisou um pagamento com valor diferente do total, ou um pagamento numa fatura já final. Não houve baixa; `motivoConferencia` explica. O staff confere no painel do Mercado Pago e dá baixa ou cancela.
- **Prorrogar** volta a fatura `Vencida` para `Aberta` com o novo vencimento (depois de hoje). A suspensão passa a contar da nova data.
- **Cancelar** não gera outra fatura para o mesmo ciclo.
- **Baixa e cancelamento** cancelam no Mercado Pago a cobrança Pix pendente (melhor esforço).
- **Isenção** tem motivo e, opcional, data final (inclusive). Durante a isenção o ciclo anda, mas não nasce fatura; depois da data, volta a cobrar no ciclo seguinte.
- As ações levam a **`versao`** lida no detalhe (409 se alguém mudou a fatura antes).

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Máquina de estados da fatura

```mermaid
stateDiagram-v2
    [*] --> Aberta: gerada (processo diário ou ativação paga)
    Aberta --> Vencida: dia seguinte ao vencimento
    Aberta --> Paga: Pix confirmado ou baixa
    Vencida --> Paga: Pix confirmado ou baixa
    Vencida --> Aberta: prorrogar
    Aberta --> Aberta: prorrogar
    Aberta --> Cancelada: cancelar
    Vencida --> Cancelada: cancelar
    Paga --> [*]
    Cancelada --> [*]
```

| Situação | Selo | Botões |
|---|---|---|
| `Aberta` | azul | **Dar baixa**, **Prorrogar**, **Cancelar** |
| `Vencida` | vermelho, com "suspende em {suspensaoPrevistaEm}" | **Dar baixa**, **Prorrogar**, **Cancelar** |
| `Paga` | verde | nenhum |
| `Cancelada` | cinza | nenhum |

`conferir: true` soma um selo amarelo "Conferir" em qualquer situação.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    participant MP as Mercado Pago
    S->>F: Faturas (filtro Vencida)
    F->>BO: GET /api/v1/faturas?situacao=Vencida&pagina=1&tamanho=20
    BO-->>F: 200 { itens, total }
    S->>F: Abre uma fatura
    F->>BO: GET /api/v1/faturas/{id}
    BO-->>F: 200 (itens, cobranças, pagamentos, versao)
    S->>F: Dar baixa (pago por transferência)
    F->>BO: POST /api/v1/faturas/{id}/baixar { pagoEm, observacao, versao }
    BO->>MP: cancela o Pix pendente (melhor esforço)
    BO-->>F: 204
    Note over BO: licença suspensa por inadimplência sem outra vencida → Ativa, produto avisado
    S->>F: Isentar a licença (na empresa)
    F->>BO: PUT /api/v1/licencas/{id}/isencao { motivo, ate }
    BO-->>F: 204
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `lista` / `vazia` / `carregando` | Filtros: empresa, produto, situação, só "Conferir", período de vencimento. Colunas: empresa (código), produto, ciclo (início–fim), vencimento, situação (selo), total, "suspende em" nas abertas e vencidas. Paginação (`total`). Ordem: vencimento mais recente primeiro |
| Detalhe | `carregado` | Cabeçalho com situação e total; vencimento (e o original, se prorrogada); itens; cobranças Pix (situação, validade, id no Mercado Pago); pagamentos (forma, valor, data, observação); motivos de conferência, prorrogação e cancelamento |
| Dar baixa | `editando` / `enviando` / `erro-campos` | Data e hora do pagamento (padrão agora), observação obrigatória ("Pix direto na conta, comprovante no e-mail"). Se a licença está suspensa por inadimplência: "A licença volta a Ativa se não houver outra fatura vencida." |
| Prorrogar | `editando` | Novo vencimento (depois de hoje) e motivo |
| Cancelar | `confirmar` | Motivo; "O ciclo não ganha outra fatura. Para cobrar de novo, ajuste à mão." |
| Isenção (na licença, [12](12-staff-licencas.md)) | `sem-isencao` / `isenta` | Selo "Isenta até {isentaAte}" (ou "Isenta"); **Isentar** abre motivo e data final opcional; **Remover isenção** com confirmação |

## Endpoints

### `GET /api/v1/faturas`

Filtros opcionais: `empresaId`, `produto` (`CRM`, `TARSYSBOT`), `situacao` (`Aberta`, `Vencida`, `Paga`, `Cancelada`), `conferir` (`true`/`false`), `vencimentoDe`, `vencimentoAte` (datas, inclusive), `pagina` (≥ 1, padrão 1), `tamanho` (1 a 100, padrão 20).

```json
{
  "itens": [
    {
      "id": "0193d2b0-...", "empresaId": "0193a100-...", "empresaCodigo": "PADARIA", "licencaId": "0193b5c2-...",
      "produto": "TARSYSBOT", "cicloInicio": "2026-12-10", "cicloFim": "2027-01-09", "vencimento": "2026-12-13",
      "situacao": "Vencida", "total": 20980, "conferir": false, "suspensaoPrevistaEm": "2026-12-21"
    }
  ],
  "total": 1
}
```

`suspensaoPrevistaEm` = vencimento + tolerância da empresa + 1; nulo em `Paga` e `Cancelada`.

### `GET /api/v1/faturas/{id}`

Os campos da lista mais:

```json
{
  "vencimentoOriginal": "2026-12-13",
  "itens": [
    { "tipo": "Plano", "descricao": "Plano BOT_INICIAL", "quantidade": 1, "precoUnitario": 14990, "total": 14990 },
    { "tipo": "Extra", "descricao": "Limite extra MaxInstancias", "quantidade": 1, "precoUnitario": 5990, "total": 5990 }
  ],
  "cobrancas": [
    { "id": "0193d2c1-...", "provedor": "MercadoPago", "idExterno": "ORD01JF...", "situacao": "Pendente", "expiraEm": "2026-12-21T03:00:00+00:00" }
  ],
  "pagamentos": [],
  "motivoConferencia": null, "motivoCancelamento": null, "motivoProrrogacao": null,
  "pagaEm": null,
  "versao": "77120"
}
```

### `POST /api/v1/faturas/{id}/{acao}`

`acao`: `baixar`, `prorrogar` ou `cancelar` (outra → 404). Resposta **204**.

| Ação | Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|---|
| `baixar` | `pagoEm` | data e hora | sim | — |
| | `observacao` | string | sim | 3 a 500 |
| `prorrogar` | `vencimento` | data | sim | depois de hoje (fuso da empresa) |
| | `motivo` | string | sim | 3 a 200 |
| `cancelar` | `motivo` | string | sim | 3 a 200 |
| todas | `versao` | string | sim | a `versao` do detalhe |

```json
{ "pagoEm": "2026-12-15T14:30:00-03:00", "observacao": "Transferência, comprovante no e-mail", "versao": "77120" }
```

### `PUT /api/v1/licencas/{id}/isencao`

Corpo `{ "motivo": "Parceiro do piloto", "ate": "2027-03-31" }` (`ate` opcional; hoje ou depois). Resposta **204**.

### `DELETE /api/v1/licencas/{id}/isencao`

Remove a isenção. Resposta **204**.

### Campos da licença no detalhe da empresa

`GET /api/v1/empresas/{id}` ([10](10-staff-empresas.md)) traz em cada `licencas[]`: `proximoVencimento` (data ou nulo, sem ciclo), `isenta`, `isentaAte` e `motivoSuspensao` (`Staff`, `Inadimplencia` ou nulo).

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Filtro fora da lista; período invertido; observação ou motivo vazio ou curto; vencimento da prorrogação hoje ou antes; `versao` inválida; isenção até uma data passada | Mensagem embaixo do campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Fatura ou licença não existe; `acao` desconhecida | "Não encontrado." e volta |
| 409 | `CONFLITO` | Ação em fatura `Paga` ou `Cancelada`; `versao` desatualizada | Use o `detail`; recarregue o detalhe |

## Situação

- **[Definido na 008]** Lista, detalhe, baixa, prorrogação, cancelamento, isenção e processo diário (vencida, lembretes, suspensão, reativação, conciliação): implementados e testados. O processo diário só roda com `Cobranca__Ativa=true` ([homologação](../processo/homologacao-render.md)).
- **[Em aberto]** Geração manual de fatura para um ciclo cancelado (hoje: não existe; o staff ajusta fora do sistema).
