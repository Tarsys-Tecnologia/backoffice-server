# 15 — Modo suporte do staff

Fontes: [spec 006](../../specs/006-modo-suporte-staff/spec.md) (FR-001 a FR-025), [contrato OpenAPI](../../specs/006-modo-suporte-staff/contracts/suporte-api.openapi.yaml), [research](../../specs/006-modo-suporte-staff/research.md) (R2 a R8), [token](../contratos/token.md) (claim `act`). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros), [01 — Entrar num produto](01-entrar-num-produto-oidc.md), [07 — Renovação](07-renovacao-do-token-e-sessao.md).

## Quando acontece

Um cliente pede ajuda e o staff da Tarsys precisa ver o CRM ou o Bot **como o cliente vê**. Em vez de pedir a senha de alguém, o staff abre no painel uma **sessão de suporte**: escolhe a empresa, o produto e escreve o motivo (o número do chamado, por exemplo). A sessão vale **60 minutos** (parâmetro `auth.suporte.duracaoMinutos` do Sistema; a empresa não muda esse prazo). Enquanto vale, o staff entra no produto do cliente pelo login único e recebe um token **da empresa cliente**, como **Administrador** com **todas as unidades**, marcado com quem ele é (claim `act`).

Regras que as telas precisam conhecer:

- **Só o staff logado no painel abre ou encerra.** A chave provisória `X-Chave-Staff` lista e consulta, mas abrir e encerrar com ela dá 403: o Backoffice precisa saber **quem** é o staff para pôr no token.
- **Uma sessão ativa por staff, empresa e produto.** Abrir de novo dá 409 com o id da ativa no `detail`: ofereça **Usar a sessão ativa**.
- **Qualquer staff encerra** a sessão de qualquer staff, antes do prazo. O produto é avisado (`AcessoRevogado` com `motivo = "SuporteEncerrado"`) e a renovação do token de suporte passa a ser recusada.
- **Nenhum token de suporte passa do fim previsto.** Perto do fim, o `expires_in` encolhe; depois, a renovação dá `invalid_grant` e um novo authorize dá `access_denied`.
- **Empresa desativada ou licença cancelada:** a sessão abre, mas o produto recusa a entrada. Licença **suspensa ou vencida** entra (o produto aplica somente leitura). Mostre a situação da empresa e da licença no painel antes de abrir (telas [10](10-staff-empresas.md) e [12](12-staff-licencas.md)).
- **Motivo:** de 10 a 500 caracteres depois de tirar os espaços das pontas. Escreva o que basta para achar o chamado; não copie dados pessoais do cliente para o motivo.
- **Desativar o staff, alterar o acesso dele ou trocar a senha** encerra todas as sessões de suporte ativas dele (`motivoEncerramento = AcessoDoStaffRevogado`, sem `encerradaPor`).

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant PA as Painel do staff
    participant BO as Backoffice
    participant FP as Front do produto (CRM/Bot)
    participant AP as API do produto
    S->>PA: Empresa, produto, motivo → "Abrir sessão de suporte"
    PA->>BO: POST /api/v1/suporte/sessoes { empresaId, produto, motivo }
    BO-->>PA: 201 { id, fimPrevisto, urlEntrada, ... }
    PA->>FP: abre urlEntrada (ex.: https://bot.../suporte?sessao={id}) em nova aba
    FP->>BO: GET /connect/authorize?client_id=bot-web&...&suporte_sessao_id={id}
    alt staff ainda sem login neste navegador
        BO-->>FP: 302 Login:UrlFront?retorno=/connect/authorize?...suporte_sessao_id={id}
        Note over FP,BO: login com código do e-mail (fluxos 02 e 03); volta ao retorno
    end
    BO-->>FP: 302 redirect_uri?code=...  (ou ?error=access_denied)
    FP->>BO: POST /connect/token (code + PKCE)
    BO-->>FP: 200 { access_token (tenant_id do cliente, act), refresh_token, expires_in ≤ restante }
    FP->>AP: Authorization: Bearer ... (faixa "Modo suporte Tarsys — {act.name}")
    S->>PA: "Encerrar"
    PA->>BO: POST /api/v1/suporte/sessoes/{id}/encerrar
    BO-->>PA: 204
    BO-)AP: AcessoRevogado { tenantId, acessoId = staff, motivo: SuporteEncerrado }
    FP->>BO: POST /connect/token (refresh)
    BO-->>FP: 400 invalid_grant → aviso "Sessão de suporte encerrada" e volta ao painel
```

## Painel do staff

### Estados da tela

| Estado | O que aparece |
|---|---|
| `formulario` | Empresa (busca da tela [10](10-staff-empresas.md); a TARSYS não aparece), produto (`CRM`, `TARSYSBOT`), motivo (contador 10–500), situação da empresa e da licença do produto escolhido. Botão **Abrir sessão de suporte** |
| `abrindo` | Botão com indicador |
| `aberta` | Card: empresa, produto, motivo, início e fim previsto (fuso de quem vê), contagem regressiva. Botão **Ir para o produto** (abre `urlEntrada` em nova aba; se `urlEntrada` for `null`, botão desabilitado com "Endereço de entrada do {produto} não configurado") e **Encerrar** |
| `ja-existe` | 409: "Você já tem uma sessão de suporte ativa nesta empresa e produto." Botão **Usar a sessão ativa** (o id está no `detail`; buscar com `GET /{id}`) |
| `lista` | Tabela: empresa (código e nome), produto, staff, motivo (truncado), início, fim previsto, situação (`Ativa` verde, `Encerrada` cinza com quem e por quê, `Expirada` cinza). Filtros: empresa, staff, produto, situação. Paginação |
| `detalhe` | Os campos do item; `encerradaPor` nulo com `AcessoDoStaffRevogado` = "Encerrada porque o acesso do staff foi revogado" |
| `confirmando-encerrar` | Modal: "Encerrar a sessão de suporte de {staff.nome} em {empresa}? O token dele no {produto} para de renovar." **Cancelar** / **Encerrar** |
| `erro` | Faixa com o `detail` e **Tentar de novo** |

### Endpoints

Todos exigem o staff: `Authorization: Bearer {token do backoffice-web}`. A chave `X-Chave-Staff` (fora de produção) só vale para `GET`.

#### `POST /api/v1/suporte/sessoes`

Pedido:

```json
{ "empresaId": "5b0e1f8a-3c2d-4e5f-8a9b-1c2d3e4f5a6b", "produto": "TARSYSBOT", "motivo": "chamado 123: campanha parada" }
```

Resposta `201` (header `Location: /api/v1/suporte/sessoes/{id}`):

```json
{
  "id": "0193b2c4-7d1e-7a00-9c2b-3d4e5f6a7b8c",
  "empresa": { "id": "5b0e1f8a-3c2d-4e5f-8a9b-1c2d3e4f5a6b", "codigo": "EXEMPLO", "nome": "Exemplo Ltda" },
  "produto": "TARSYSBOT",
  "staff": { "id": "8a1c2b3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d", "nome": "Ana Staff" },
  "motivo": "chamado 123: campanha parada",
  "iniciadaEm": "2026-12-07T14:00:00+00:00",
  "fimPrevisto": "2026-12-07T15:00:00+00:00",
  "encerradaEm": null,
  "encerradaPor": null,
  "motivoEncerramento": null,
  "situacao": "Ativa",
  "urlEntrada": "https://bot.tarsys.com.br/suporte?sessao=0193b2c4-7d1e-7a00-9c2b-3d4e5f6a7b8c"
}
```

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | `errors.motivo`, `errors.produto` ou `errors.empresaId` (inclui a TARSYS) | Mensagem no campo |
| 401 | `NAO_AUTORIZADO` | Sem token ou token vencido | Renovar ([07](07-renovacao-do-token-e-sessao.md)) ou login |
| 403 | `PROIBIDO` | Chave provisória, token que não é de staff, staff desativado | "Só o staff logado no painel abre sessão de suporte." |
| 404 | `NAO_ENCONTRADO` | Empresa inexistente | Recarregar a busca de empresas |
| 409 | `CONFLITO` | Já existe a ativa (id no `detail`) | Estado `ja-existe` |

#### `GET /api/v1/suporte/sessoes`

| Query | Tipo | Regra | Exemplo |
|---|---|---|---|
| `empresaId` | uuid | opcional | `5b0e1f8a-...` |
| `staffId` | uuid | opcional (o `id` do staff) | `8a1c2b3d-...` |
| `produto` | texto | `CRM` ou `TARSYSBOT` | `TARSYSBOT` |
| `situacao` | texto | `Ativa`, `Encerrada` ou `Expirada` (pela hora do servidor) | `Ativa` |
| `pagina` | inteiro | ≥ 1, padrão 1 | `1` |
| `tamanhoPagina` | inteiro | 1–100, padrão 50 | `20` |

Resposta `200`: `{ "itens": [ <SessaoSuporte> ], "total": 4, "pagina": 1, "tamanhoPagina": 20 }`, do início mais recente para o mais antigo. 400 `VALIDACAO` para filtro inválido.

#### `GET /api/v1/suporte/sessoes/{id}`

`200` com o mesmo objeto do item da lista; `404 NAO_ENCONTRADO`.

#### `POST /api/v1/suporte/sessoes/{id}/encerrar`

Sem corpo. `204`. `403` com a chave; `404` inexistente; `409 CONFLITO` se já encerrada ou expirada (recarregue o detalhe).

## Front do produto (CRM e Bot)

1. **Rota de entrada de suporte** (o endereço que o produto combina com a Tarsys e que vai na configuração `Suporte:UrlEntrada:<PRODUTO>` do Backoffice, com `{id}` no lugar do id). Ela lê o id da URL, guarda junto com `state` e inicia o authorize normal ([01](01-entrar-num-produto-oidc.md)) com um parâmetro a mais: `suporte_sessao_id={id}`. Sem o parâmetro o staff é recusado no produto, como sempre.
2. **Callback e token**: iguais ao [01](01-entrar-num-produto-oidc.md). O token tem `tenant_id` do cliente, `cargo = "Administrador"`, `unidades = "*"` e `act = { "sub", "name", "suporte_id" }` ([token](../contratos/token.md)). O `sub` é do staff, não de um acesso da empresa.
3. **Faixa fixa** enquanto houver `act` no token: "Modo suporte Tarsys — {act.name}" (o texto exato é do front de cada produto). Não mostre a faixa sem `act`.
4. **Renovação** ([07](07-renovacao-do-token-e-sessao.md)): igual, mas o `expires_in` pode ser menor que 600 perto do fim da sessão. `invalid_grant` = a sessão de suporte acabou (prazo ou encerramento): aviso "Sessão de suporte encerrada" e link de volta ao painel. Não tente um novo authorize automático: ele dará `access_denied`.
5. **Recusas no authorize**: `?error=access_denied&error_description=Sessão de suporte inválida.` — a descrição é sempre a mesma (sessão de outro staff, encerrada, vencida, produto errado, empresa desativada, licença cancelada, id malformado). Mostre "Não foi possível entrar em modo suporte. Volte ao painel e confira a sessão."
6. **`AcessoRevogado` com `motivo = "SuporteEncerrado"`** (API do produto): aplica a regra de sempre, `iat < revogadoEm` para aquele `sub` **na empresa do evento** ([eventos](../contratos/eventos/README.md)).

## Estados no front do produto

| Estado | O que aparece |
|---|---|
| `entrando-em-suporte` | "Entrando em modo suporte…" enquanto vai e volta do authorize |
| `suporte` | O produto normal, com a faixa do modo suporte |
| `suporte-recusado` | Mensagem do item 5 e link para o painel |
| `suporte-encerrado` | Mensagem do item 4 e link para o painel; limpar os tokens |

## Ainda aberto

- O caminho exato da rota de entrada de cada produto (combinar com o CRM e o Bot; o Backoffice só guarda o endereço).
- O texto exato da faixa (de cada produto).
