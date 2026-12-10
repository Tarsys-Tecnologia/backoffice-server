# Contrato de entrada: aviso do Mercado Pago (spec 008)

Rota anônima que o Mercado Pago chama quando uma order muda (research R7). Formato do Mercado Pago, não nosso: o que estiver marcado **[Builder: conferir]** é revisto na documentação oficial na implementação.

## Pedido

```
POST /api/v1/integracao/mercadopago/avisos?type=order&data.id=<id da order>
x-signature: ts=<segundos ou milissegundos>,v1=<hex do HMAC>
x-request-id: <uuid do Mercado Pago>
Content-Type: application/json

{ "type": "order", "action": "order.processed", "data": { "id": "<id da order>" } }
```

- O `data.id` vem na query e no corpo [Builder: conferir qual vale para a assinatura; o NexusBot usa o da query].
- `type`/tópico esperado: `order`. Outros tópicos → 200 sem fazer nada (registrado no log).

## Autenticidade

1. Lê `ts` e `v1` do `x-signature`. Faltando algum → 401.
2. Manifesto: `id:<data.id>;request-id:<x-request-id>;ts:<ts>;` (parte ausente é omitida; `data.id` só com letras e dígitos vai em minúsculas).
3. `HMAC-SHA256(MercadoPago:SegredoAviso, manifesto)` em hexadecimal, comparado em tempo constante com `v1`. Diferente → 401.
4. `ts` fora de ±10 min do relógio do servidor → 401 (replay).

## Processamento

1. Assinatura válida → consulta `GET /v1/orders/{data.id}` no Mercado Pago (o corpo do aviso nunca é a prova).
2. Order desconhecida no Backoffice (sem `CobrancaGateway` com esse `IdExterno`) → 200, log de aviso.
3. Order paga (`status = processed`, `status_detail = accredited` [Builder: conferir]) → `RegistrarPagamentoGatewayCommand(idExterno, valorPago, pagaEm)`:
   - valor igual ao total da fatura → fatura `Paga`, cobrança `Paga`, e-mail "pagamento confirmado", reativação se a suspensão foi por inadimplência;
   - valor diferente → fatura marcada `Conferir` com o motivo; sem baixa;
   - pagamento já registrado (mesmo `IdExterno`) → nada muda.
4. Order expirada ou cancelada → cobrança `Expirada`/`Cancelada`; a fatura não muda.

## Respostas

| Caso | HTTP |
|---|---|
| Assinatura ausente, inválida ou velha | 401 (corpo vazio) |
| Processado, ignorado ou repetido | 200 |
| Falha ao consultar o Mercado Pago | 500 (o Mercado Pago reenvia; a conciliação diária cobre) |

Nenhuma resposta traz dado interno. Todo caso fica no log com o `correlationId`, sem o segredo e sem o corpo inteiro.

## Configuração

`MercadoPago__SegredoAviso` (assinatura secreta do painel do Mercado Pago) e `MercadoPago__UrlAviso` (esta rota, pública, registrada no painel). Sem o segredo, todo aviso → 401.
