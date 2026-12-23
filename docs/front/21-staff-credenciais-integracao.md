# 21 — Staff: credenciais de integração

Fontes: [spec 009](../superpowers/specs/2026-12-22-auditoria-e-credenciais-integracao-design.md), [contrato OpenAPI](../contratos/credenciais-integracao-api.openapi.yaml), [token.md](../contratos/token.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). A auditoria dessas ações aparece na [22](22-staff-auditoria.md).

## Quando acontece

Quando um produto da empresa precisa chamar outro (ex.: o CRM do piloto chamando o Bot), o staff cria uma **credencial de integração** para aquela empresa e aquele produto. O sistema devolve um `clientId` e um `segredo`, que o staff entrega a quem configura o produto chamador. O produto troca os dois em `POST /connect/token` ([token.md](../contratos/token.md)) e recebe um token com `tenant_id` da empresa, `aud` do produto e escopo `<produto>.integracao`.

Rota sugerida: **Empresa → Credenciais de integração** (`/empresas/{empresaId}/credenciais-integracao`). Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

Regras que a tela precisa conhecer:

- **O segredo aparece uma vez**, na resposta da criação e na da troca de segredo. A listagem nunca o traz, nem a auditoria. Depois de fechar o aviso, ninguém consegue vê-lo de novo.
- **Produto**: qualquer produto licenciável do catálogo (`CRM`, `TARSYSBOT`, ...). `BACKOFFICE` e códigos inexistentes são recusados (422).
- **Descrição**: 3 a 150 caracteres. Diz para que serve ("CRM do piloto chamando o Bot").
- **Trocar o segredo** invalida o antigo na hora; o produto chamador precisa receber o novo antes de a próxima troca de token.
- **Revogar** apaga o acesso na hora e é definitivo: a credencial fica na lista como `Revogada`, sem botões. Revogar de novo responde 204 e não muda nada.
- **Empresa desativada** faz o token ser recusado (`invalid_client`); ao reativar a empresa, as credenciais `Ativa` voltam a funcionar. Não há ação na tela para isso.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    participant P as Produto chamador (ex.: CRM)
    S->>F: Nova credencial (produto CRM, descrição)
    F->>BO: POST /api/v1/empresas/{empresaId}/credenciais-integracao { produto, descricao }
    BO-->>F: 201 { id, clientId, segredo }  (Cache-Control: no-store)
    F-->>S: Mostra o segredo uma vez: "Copie agora, não será mostrado de novo"
    S->>P: Entrega clientId e segredo (fora do sistema)
    P->>BO: POST /connect/token (client_credentials)
    BO-->>P: access_token (tenant_id, aud, scope)
    S->>F: Revogar
    F->>BO: POST .../{id}/revogar
    BO-->>F: 204
    P->>BO: POST /connect/token
    BO-->>P: 400/401 invalid_client
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `lista` / `vazia` / `carregando` | Colunas: produto, descrição, `clientId`, situação (selo), criada em, segredo trocado em. Mais recente primeiro; revogadas incluídas. Vazia: "Esta empresa ainda não tem credenciais de integração." |
| Lista | `Ativa` | Selo verde; botões **Trocar segredo** e **Revogar** |
| Lista | `Revogada` | Selo cinza; sem botões |
| Nova credencial | `editando` / `enviando` / `erro-campos` | Produto (lista dos licenciáveis) e descrição. Erros embaixo do campo |
| Segredo gerado | `mostrando-segredo` | Caixa com o `clientId` e o `segredo`, botão **Copiar**, aviso destacado: **"Copie agora, não será mostrado de novo."** O botão **Fechar** só habilita depois de copiar ou de confirmar "Já guardei o segredo". Não guarde o segredo em `localStorage`, log ou analytics; descarte da memória ao fechar |
| Trocar segredo | `confirmar` → `mostrando-segredo` | Confirmação: "O segredo atual deixa de funcionar agora." Depois, a mesma caixa de segredo |
| Revogar | `confirmar` | "A credencial deixa de funcionar agora e não pode ser reativada. Para voltar a integrar, crie outra." |

## Endpoints

### `GET /api/v1/empresas/{empresaId}/credenciais-integracao`

Resposta **200**, lista sem paginação, mais recente primeiro (sem `segredo`). Os campos de cada item estão em `CredencialIntegracao` no [contrato](../contratos/credenciais-integracao-api.openapi.yaml): `id`, `clientId`, `produto`, `descricao`, `situacao` (`Ativa` ou `Revogada`), `criadaEm`, `revogadaEm` e `segredoTrocadoEm` (os dois últimos nulos quando não houve).

### `POST /api/v1/empresas/{empresaId}/credenciais-integracao`

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `produto` | string | sim | produto licenciável do catálogo |
| `descricao` | string | sim | 3 a 150 |

```json
{ "produto": "CRM", "descricao": "CRM do piloto chamando o Bot" }
```

Resposta **201** com `Cache-Control: no-store`:

```json
{ "id": "0193d2b0-...", "clientId": "int-crm-3f9a0c71b2de", "segredo": "q8Zr...43 caracteres..." }
```

### `POST /api/v1/empresas/{empresaId}/credenciais-integracao/{id}/trocar-segredo`

Sem corpo. Resposta **200** `{ "segredo": "..." }` (aparece só aqui).

### `POST /api/v1/empresas/{empresaId}/credenciais-integracao/{id}/revogar`

Sem corpo. Resposta **204**.

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Descrição fora de 3 a 150 caracteres | Mensagem embaixo do campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Empresa não existe; credencial não existe ou é de outra empresa | "Não encontrado." e volta |
| 422 | `REGRA_NEGOCIO` | Produto inexistente ou não licenciável (ex.: `BACKOFFICE`); trocar o segredo de credencial revogada | Use o `detail`; no segundo caso recarregue a lista |

## Situação

- **[Definido na 009]** Criar, listar, trocar o segredo e revogar implementados e testados, com o token `client_credentials` do produto ([token.md](../contratos/token.md)) e a auditoria sem o segredo ([22](22-staff-auditoria.md)).
- **[Em aberto]** Credencial criada pelo próprio cliente e prazo de validade do segredo: fora desta feature.
