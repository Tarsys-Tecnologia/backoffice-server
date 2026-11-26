# Mensagem de e-mail na fila (contrato interno)

Usado quando um caso de uso chama `IFilaEmail.Enfileirar` (convite, redefinição de senha, avisos — FR-016a). O e-mail vira uma linha em `comum.OutboxMensagem` com `Tipo = Email` e `Destino = SMTP` ([data-model](../data-model.md#outboxmensagem)).

## Conteúdo antes de cifrar

```json
{
  "versao": 1,
  "para": [{ "email": "carlos@exemplo.com.br", "nome": "Carlos Lima" }],
  "assunto": "Seu acesso ao Tarsys",
  "html": "<p>...</p>",
  "texto": "...",
  "categoria": "Convite"
}
```

| Campo | Tipo | Obrigatório | Regra |
|---|---|---|---|
| `versao` | int | sim | `1` |
| `para` | array de `{ email, nome? }` | sim | 1 a 10 destinatários; e-mail válido |
| `assunto` | string | sim | Até 200 caracteres |
| `html` | string | sim | Corpo HTML |
| `texto` | string | sim | Corpo em texto puro (mesmo conteúdo) |
| `categoria` | string | sim | `Convite`, `RedefinicaoSenha`, `AvisoBloqueio`, ... (só para log e métrica) |

O JSON inteiro é cifrado com Data Protection (propósito `Tarsys.Backoffice.Email.v1`) e gravado em `Conteudo`. O log e o `UltimoErro` só levam `Id`, `categoria` e o código do erro, **nunca** destinatário, assunto ou corpo (Art. XI). O remetente vem da configuração (`Email:Remetente`), não da mensagem.

## Entrega

Mesmo worker e mesma política de retentativa dos webhooks (1 min, 5 min, 15 min, 1 h, 6 h; `Falhou` depois da 5ª). Erro de SMTP permanente (5xx, ex.: destinatário inválido) → `Falhou` direto. Erro temporário (4xx de SMTP, conexão) → nova tentativa.
