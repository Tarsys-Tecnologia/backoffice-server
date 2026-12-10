# 20 — Minha empresa: faturas e pagamento com Pix

Fontes: [spec 008, US3 e US4](../../specs/008-cobranca-e-gateway/spec.md), [contrato OpenAPI](../../specs/008-cobranca-e-gateway/contracts/cobranca-api.openapi.yaml). Comum: [00 — Referência](00-referencia-comum.md) (§5 erros). Login e token do `conta-web`: [01](01-entrar-num-produto-oidc.md), [07](07-renovacao-do-token-e-sessao.md). Minha empresa: [09](09-minha-empresa-gestao-de-acessos.md). Lado do staff: [19](19-staff-faturas.md).

## Quando acontece

O **Administrador** da empresa vê as faturas de todas as licenças da empresa e paga com **Pix** pelo Mercado Pago. Ele chega aqui pelo menu "Faturas" da área Minha empresa ou pelo link dos e-mails de cobrança (fatura disponível, lembrete, licença suspensa, pagamento confirmado).

Regras que a tela precisa conhecer:

- **Só o Administrador**: o token do `conta-web` precisa do escopo **`backoffice.financeiro`** (peça junto com `backoffice.acessos` no login, [01](01-entrar-num-produto-oidc.md)). Gerente e Colaborador recebem 403: não mostre o menu para eles. O cargo é relido a cada pedido: um Administrador rebaixado passa a receber 403.
- **Dinheiro em centavos** (`20980` = R$ 209,80).
- **Pix só para fatura `Aberta` ou `Vencida`**. Pedir de novo enquanto o Pix vale devolve **o mesmo** código; depois que expira, nasce outro.
- **O Pix vale até a data prevista da suspensão** (vencimento + tolerância), no mínimo 30 minutos e no máximo 30 dias.
- **A confirmação não é instantânea**: o Mercado Pago avisa o Backoffice, que dá baixa. A tela consulta a fatura até ela virar `Paga`.
- **Licença cancelada**: a fatura continua devida, mas o Pix pela tela é recusado (422); a empresa fala com a Tarsys.
- **Aviso de cobrança para todos os cargos**: `GET /api/v1/empresa` traz, por produto, `cobranca.faturaVencida` e `cobranca.suspensaoPrevistaEm` (sem valores). Mostre a faixa para Administrador e Gerente ([09](09-minha-empresa-gestao-de-acessos.md)).

Todas as chamadas levam `Authorization: Bearer <access_token>` do `conta-web`.

## Diagrama

```mermaid
sequenceDiagram
    actor A as Administrador
    participant ME as Minha empresa (conta-web)
    participant BO as Backoffice
    participant MP as Mercado Pago
    A->>ME: Faturas
    ME->>BO: GET /api/v1/empresa/faturas?pagina=1
    BO-->>ME: 200 { itens, total }
    A->>ME: Abre a fatura vencida
    ME->>BO: GET /api/v1/empresa/faturas/{id}
    BO-->>ME: 200 (itens, total, suspensaoPrevistaEm)
    A->>ME: Pagar com Pix
    ME->>BO: POST /api/v1/empresa/faturas/{id}/pix
    BO->>MP: cria a order Pix (ou reaproveita a válida)
    alt criado
        BO-->>ME: 200 { codigoPix, qrBase64, expiraEm, valor }
    else Mercado Pago fora do ar
        BO-->>ME: 503 GATEWAY_INDISPONIVEL
    end
    A->>MP: paga no app do banco
    MP->>BO: aviso da order (assinado)
    loop a cada 5 s, até 10 min
        ME->>BO: GET /api/v1/empresa/faturas/{id}
        BO-->>ME: 200 (situacao)
    end
    Note over ME: situacao = Paga → "Pagamento confirmado"
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `lista` / `vazia` / `carregando` | Filtro de situação. Colunas: produto, ciclo, vencimento, situação (selo), total. Faixa vermelha no topo se alguma está `Vencida`: "Há fatura vencida. A licença do {produto} será suspensa em {suspensaoPrevistaEm}." Vazia: "Nenhuma fatura ainda." |
| Detalhe | `aberta` / `vencida` / `paga` / `cancelada` | Itens (descrição, quantidade, unitário, total), total, vencimento. Aberta e Vencida: botão **Pagar com Pix**; Vencida com a data da suspensão. Paga: "Paga em {pagaEm}". Cancelada: sem botão |
| Pix | `gerando` / `aguardando` / `confirmado` / `expirado` / `indisponivel` | **aguardando**: QR (imagem de `qrBase64`; sem ela, gere o QR a partir de `codigoPix`), o copia-e-cola com **Copiar**, valor, "Válido até {expiraEm}" e "Aguardando a confirmação do pagamento…". **confirmado**: "Pagamento confirmado. Obrigado!" e volta ao detalhe. **expirado** (passou `expiraEm` sem pagar): **Gerar outro Pix**. **indisponivel** (503): "O meio de pagamento não respondeu. Tente de novo em alguns minutos." com **Tentar de novo** |
| Tempo esgotado | `aguardando` há 10 min | "Ainda não recebemos a confirmação. Se você já pagou, ela chega em alguns minutos; você também recebe um e-mail." Para de consultar |

## Endpoints

### `GET /api/v1/empresa/faturas`

Query: `situacao` (`Aberta`, `Vencida`, `Paga`, `Cancelada`, opcional), `pagina` (≥ 1, padrão 1), `tamanhoPagina` (1 a 100, padrão 20). Só as faturas da empresa do token, vencimento mais recente primeiro.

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

### `GET /api/v1/empresa/faturas/{id}`

Os campos da lista mais `itens` e `pagaEm`. Sem cobranças, pagamentos nem observações internas do staff. Fatura de outra empresa → 404.

```json
{
  "id": "0193d2b0-...", "produto": "TARSYSBOT", "cicloInicio": "2026-12-10", "cicloFim": "2027-01-09",
  "vencimento": "2026-12-13", "situacao": "Vencida", "total": 20980, "suspensaoPrevistaEm": "2026-12-21",
  "itens": [
    { "tipo": "Plano", "descricao": "Plano BOT_INICIAL", "quantidade": 1, "precoUnitario": 14990, "total": 14990 },
    { "tipo": "Extra", "descricao": "Limite extra MaxInstancias", "quantidade": 1, "precoUnitario": 5990, "total": 5990 }
  ],
  "pagaEm": null
}
```

### `POST /api/v1/empresa/faturas/{id}/pix`

Sem corpo. Resposta **200**:

```json
{
  "faturaId": "0193d2b0-...",
  "codigoPix": "00020101021226940014br.gov.bcb.pix...",
  "qrBase64": "iVBORw0KGgoAAAANSUhEUgAA...",
  "expiraEm": "2026-12-21T03:00:00+00:00",
  "valor": 20980
}
```

`qrBase64` é PNG em base64 (use `data:image/png;base64,{qrBase64}`); pode vir nulo.

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | `situacao` fora da lista; página ou tamanho fora da faixa | Volta ao filtro padrão |
| 401 | — | Token ausente ou vencido | Renova o token ([07](07-renovacao-do-token-e-sessao.md)) |
| 403 | `PROIBIDO` | Sem o escopo `backoffice.financeiro` ou não é Administrador ativo | Esconde o menu; "Só o Administrador da empresa vê e paga as faturas." |
| 404 | `NAO_ENCONTRADO` | Fatura não existe ou é de outra empresa | "Fatura não encontrada." e volta à lista |
| 409 | `CONFLITO` | Pix de fatura `Paga` ou `Cancelada` | Recarrega o detalhe |
| 422 | `REGRA_NEGOCIO` | Licença da fatura cancelada; nem o acesso nem a empresa têm e-mail (o Mercado Pago pede o e-mail do pagador) | Mostra o `detail` |
| 503 | `GATEWAY_INDISPONIVEL` | Mercado Pago não respondeu ou recusou | Estado `indisponivel`, com **Tentar de novo**. A fatura não mudou |

## Situação

- **[Definido na 008]** Lista, detalhe, Pix, aviso do Mercado Pago com baixa automática, e-mails e aviso de cobrança em `GET /empresa`: implementados e testados com o gateway simulado.
- **[Em aberto]** Intervalo e tempo máximo da consulta durante o "aguardando" (proposta: 5 s por até 10 min).
- **[Depende do Lucas]** Conta e credenciais do Mercado Pago e a URL pública do aviso registrada no painel ([homologação](../processo/homologacao-render.md)).
