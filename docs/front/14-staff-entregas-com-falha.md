# 14 — Staff: entregas com falha

Fontes: [spec 004, US6](../../specs/004-contrato-com-produtos/spec.md) (FR-018, FR-019), [contrato OpenAPI](../../specs/004-contrato-com-produtos/contracts/staff-produtos-api.openapi.yaml), [research R10](../../specs/004-contrato-com-produtos/research.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Quem gera os eventos: [10](10-staff-empresas.md), [11](11-staff-unidades.md), [12](12-staff-licencas.md), [13](13-staff-acessos.md).

## Quando acontece

O Backoffice avisa os produtos (CRM e Bot) por eventos e manda e-mails (convite, código, redefinição de senha) por uma fila. Se o produto está fora do ar, o item é tentado de novo sozinho, com espera crescente; depois da última tentativa ele fica **Falhou** e para. Se o produto recusa o evento (segredo errado, por exemplo) ou o servidor de e-mail recusa o envio de vez, ele fica **Falhou** na hora.

O staff abre **Entregas com falha**, vê o que parou, corrige a causa fora do painel (configuração do destino, segredo, SMTP) e manda reenviar: um item ou todos de um destino. O item volta para a fila com o **mesmo id**: o produto que já tinha recebido reconhece e ignora a repetição.

Regras que a tela precisa conhecer:

- **Só aparece o que falhou de vez.** Pendente e entregue não aparecem e não podem ser reenviados (422).
- **Nada do conteúdo aparece:** nem o corpo do evento, nem o texto do e-mail. A lista traz só tipo, destino, empresa, data, tentativas e o último erro.
- **Reenviar não garante entrega:** se a causa não foi corrigida, o item tenta de novo e volta a falhar.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    participant W as Fila (worker)
    participant P as CRM / Bot / SMTP
    S->>F: abre "Entregas com falha"
    F->>BO: GET /api/v1/outbox/falhas?destino=&tipo=&empresaId=&pagina=1&tamanhoPagina=20
    BO-->>F: 200 { itens, total, pagina, tamanhoPagina }
    S->>F: corrige a causa fora do painel e clica "Reenviar" (item) ou "Reenviar todos do destino"
    alt um item
        F->>BO: POST /api/v1/outbox/{id}/reenviar
        BO-->>F: 204
    else destino inteiro
        F->>BO: POST /api/v1/outbox/reenviar { destino }
        BO-->>F: 200 { quantidade }
    end
    F->>BO: GET /api/v1/outbox/falhas (recarrega)
    W->>P: entrega de novo, mesmo id (em segundos)
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `carregando` | Esqueleto da tabela |
| `vazia` | "Nenhuma entrega com falha." (com filtros: "Nenhuma entrega com falha para esses filtros.") |
| `lista` | Tabela: tipo (Evento / E-mail), evento e versão (`eventType` v`versao`, só para evento), destino, empresa (código e nome, buscados no detalhe da empresa; vazio para e-mail), criado em (fuso de quem está vendo), tentativas, último erro (truncado, completo ao passar o mouse). Filtros: destino (lista fixa `CRM`, `TARSYSBOT`, `SMTP` + texto livre), tipo, empresa. Paginação. Botão **Reenviar** por linha; botão **Reenviar todos de {destino}** quando o filtro de destino está preenchido |
| `confirmando-destino` | Modal: "Reenviar {total} entregas com falha para {destino}? Corrija a causa antes, senão elas voltam a falhar." Botões **Cancelar** e **Reenviar** |
| `reenviando` | Botão com indicador; linha ou modal desabilitados |
| `reenviado` | Aviso: "Item de volta à fila." ou "{quantidade} itens de volta à fila." e a lista recarrega (o item some dela) |
| `erro` | Faixa com o `detail` e **Tentar de novo** |

## Endpoints

Todos exigem o staff: `Authorization: Bearer {token do backoffice-web}` (fora de produção também `X-Chave-Staff`, até o painel do staff ter login). Todas as ações de reenvio ficam na auditoria.

### `GET /api/v1/outbox/falhas`

| Query | Tipo | Obrigatório | Regra | Exemplo |
|---|---|---|---|---|
| `destino` | string | não | Até 50 caracteres; igual ao destino (`CRM`, `TARSYSBOT`, `SMTP`) | `CRM` |
| `tipo` | string | não | `Webhook` ou `Email` | `Webhook` |
| `empresaId` | uuid | não | | `0193a1b2-...` |
| `pagina` | inteiro | não | ≥ 1, padrão 1 | `1` |
| `tamanhoPagina` | inteiro | não | 1 a 100, padrão 20 | `20` |

Resposta **200**, mais antigas primeiro:

```json
{
  "itens": [
    {
      "id": "0193a1c4-7e2f-7a10-9c3e-5b8d2f1a6e40",
      "tipo": "Webhook",
      "eventType": "TenantProvisionado",
      "versao": 2,
      "destino": "CRM",
      "empresaId": "0193a1b2-1111-7000-8000-000000000010",
      "criadoEm": "2026-12-05T13:02:11Z",
      "tentativas": 6,
      "ultimoErro": "HTTP 401 do receptor"
    },
    {
      "id": "0193a1c9-02aa-7c55-8f10-77e3d1b0c912",
      "tipo": "Email",
      "eventType": null,
      "versao": null,
      "destino": "SMTP",
      "empresaId": null,
      "criadoEm": "2026-12-05T14:40:00Z",
      "tentativas": 6,
      "ultimoErro": "SMTP 550: caixa inexistente"
    }
  ],
  "total": 2,
  "pagina": 1,
  "tamanhoPagina": 20
}
```

| Campo | Tipo | Observação |
|---|---|---|
| `id` | uuid | Para evento, é o `eventId` que o produto recebe |
| `tipo` | `Webhook` \| `Email` | Mostre "Evento" ou "E-mail" |
| `eventType`, `versao` | string, inteiro ou `null` | `null` para e-mail |
| `destino` | string | `CRM`, `TARSYSBOT` ou o destino de e-mail (`SMTP`) |
| `empresaId` | uuid ou `null` | `null` para e-mail |
| `criadoEm` | data-hora UTC | |
| `tentativas` | inteiro | Quantas vezes tentou |
| `ultimoErro` | string ou `null` | Texto técnico; mostre como está |

### `POST /api/v1/outbox/{id}/reenviar`

Sem corpo. Resposta **204**: o item volta para a fila, com as tentativas zeradas e a próxima tentativa imediata, mantendo o mesmo id. O último erro continua até a próxima tentativa.

### `POST /api/v1/outbox/reenviar`

```json
{ "destino": "CRM" }
```

Resposta **200** com quantos voltaram para a fila (pode ser 0):

```json
{ "quantidade": 3 }
```

## Erros e o que a tela faz

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | `tipo` fora de `Webhook`/`Email`, `pagina` < 1, `tamanhoPagina` fora de 1–100, `destino` vazio ou com mais de 50 caracteres | Mensagem no filtro ou no modal |
| 401 | `NAO_AUTORIZADO` | Sem token/chave, ou token vencido | Voltar ao login do painel |
| 403 | `PROIBIDO` | Token que não é do staff | "Sem permissão." |
| 404 | `NAO_ENCONTRADO` | Item não existe | "Item não encontrado." e recarregar a lista |
| 422 | `REGRA_NEGOCIO` | Item não está **Falhou** (já foi reenviado por outra pessoa, ou entregue) | "Este item já não está com falha." e recarregar a lista |

## Sessão e tempos

| Item | Valor |
|---|---|
| Tentativas automáticas antes de **Falhou** | Produto fora do ar (5xx, 408, 429, timeout): 6, com esperas de 1 min, 5 min, 15 min, 1 h e 6 h. Recusa do produto (outro 4xx, ex.: segredo errado): falha na primeira |
| Depois do reenvio | O worker pega o item em segundos |
| Itens com falha | Ficam até serem reenviados (a limpeza só apaga os entregues, depois de 30 dias) |

## Situação

- **[Definido na 004]** Lista e reenvio (um e por destino) implementados e testados (US6): o item volta com o mesmo id, o produto recebe de novo e deduplica, o e-mail reenviado chega; tudo auditado.
- **[Proposta]** Busca do nome da empresa pelo `empresaId` no detalhe da empresa ([10](10-staff-empresas.md)), com cache na tela.
