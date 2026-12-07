# 11 — Staff: unidades da empresa

Fontes: [spec 002, US3](../../specs/002-cadastro-minimo-staff/spec.md), [contrato OpenAPI](../../specs/002-cadastro-minimo-staff/contracts/staff-api.openapi.yaml), [data-model](../../specs/002-cadastro-minimo-staff/data-model.md). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Empresa: [10 — Staff: empresas](10-staff-empresas.md).

## Quando acontece

A empresa abre, fecha ou renomeia uma loja depois do cadastro. Unidade é o que os produtos chamam de "loja": o `id` da unidade é o mesmo que o CRM e o Bot vão usar, então **unidade não é apagada**, só desativada (e pode voltar).

Regras que a tela precisa conhecer:

- A empresa sempre tem **ao menos uma unidade ativa**. Desativar a última responde 422.
- Nome de 1 a 100 caracteres, **único na empresa sem diferenciar maiúsculas** e sem contar espaços nas pontas ("Loja Centro" e " loja centro " são o mesmo nome). Vale também para unidades desativadas.
- **Limite de unidades** (spec 007): com `MaxUnidades` numa licença não cancelada, incluir ou reativar unidade além do limite responde `422 LIMITE_LICENCA_ATINGIDO` (`errors.unidades`). Com licenças de CRM e Bot, vale o **menor** limite; licença cancelada não conta. Desativar uma unidade libera a vaga.
- Duas pessoas mexendo nas unidades da mesma empresa ao mesmo tempo: a API faz uma depois da outra. Se as duas tentarem desativar as duas últimas ativas, só a primeira passa; a segunda recebe 422.

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff (detalhe da empresa)
    participant BO as Backoffice
    S->>F: Adicionar unidade
    F->>BO: POST /api/v1/empresas/{id}/unidades { nome }
    BO-->>F: 201 { id } ou 409 CONFLITO (nome em uso)
    S->>F: Renomear
    F->>BO: PUT /api/v1/empresas/{id}/unidades/{unidadeId} { nome }
    BO-->>F: 204 ou 409 CONFLITO
    S->>F: Desativar / Reativar
    F->>BO: POST .../unidades/{unidadeId}/desativar (ou /reativar)
    BO-->>F: 204 ou 422 REGRA_NEGOCIO (última ativa)
    F->>BO: GET /api/v1/empresas/{id} (recarrega a lista)
```

## Estados da tela

Fica dentro do detalhe da empresa ([10](10-staff-empresas.md)), na lista de unidades.

| Tela | Estado | O que aparece |
|---|---|---|
| Lista de unidades | `lista` | Nome e situação. Ativas primeiro; desativadas em cinza com selo "Desativada". Por linha: **Renomear** e **Desativar** (ou **Reativar**). Botão **Adicionar unidade** |
| Lista de unidades | uma ativa só | **Desativar** desabilitado na última ativa, com dica "A empresa precisa de ao menos uma unidade ativa." (a API recusa de qualquer jeito) |
| Adicionar / Renomear | `editando` / `enviando` / `erro-campo` | Campo nome inline. 409: "Já existe uma unidade com este nome." |
| Desativar | `confirmar` | "Desativar Loja Norte? Ela some dos produtos para novos lançamentos." **[Proposta: texto; o efeito nos produtos vem nas specs deles]** |

Depois de qualquer ação com sucesso, recarregue o detalhe da empresa.

## Endpoints

### `POST /api/v1/empresas/{id}/unidades`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `nome` | string | sim | 1 a 100; único na empresa sem diferenciar maiúsculas | `"Loja Sul"` |

Resposta **201** com `Location: /api/v1/empresas/{id}/unidades/{unidadeId}` e `{ "id": "0193a1d0-..." }`. Nasce ativa e entra na auditoria.

### `PUT /api/v1/empresas/{id}/unidades/{unidadeId}`

Corpo igual ao do `POST` (`{ "nome": "Loja Sul 2" }`). Resposta **204**.

### `POST /api/v1/empresas/{id}/unidades/{unidadeId}/desativar` e `/reativar`

Sem corpo. Resposta **204**. Reativar uma unidade já ativa (ou desativar uma já desativada que não seja a última) também responde 204: a ação é idempotente.

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Nome vazio ou com mais de 100 caracteres | Mensagem no campo |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada, ou produção | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Empresa não existe, ou a unidade não existe **nesta empresa** | "Não encontrada." e recarrega o detalhe |
| 409 | `CONFLITO` | Nome já usado por outra unidade da empresa | Mensagem no campo |
| 422 | `REGRA_NEGOCIO` | Desativar a última unidade ativa | "A empresa precisa de ao menos uma unidade ativa." |
| 422 | `LIMITE_LICENCA_ATINGIDO` | Incluir ou reativar com as unidades ativas já no `MaxUnidades` (o menor das licenças) **[Definido na 007]** | Mostre o `detail` ("A licença permite 3 unidade(s) ativa(s)..."); sugira desativar outra unidade |

```json
{
  "type": "https://tarsys.com.br/erros/REGRA_NEGOCIO",
  "title": "Regra de negócio",
  "status": 422,
  "detail": "A empresa precisa de ao menos uma unidade ativa.",
  "instance": "/api/v1/empresas/0193a1b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b/unidades/0193a1d0-0000-7000-8000-000000000000/desativar",
  "code": "REGRA_NEGOCIO",
  "correlationId": "01a231c6d18978d5ad202281f6e177b4"
}
```

## Situação

- **[Definido]** Incluir, renomear, desativar e reativar: implementados e testados na spec 002 (US3).
- **[Definido na 007]** `MaxUnidades` ao incluir e reativar, inclusive com dois pedidos ao mesmo tempo (só um passa).
- **[Definido na 004]** Cada inclusão, renomeação, desativação ou reativação avisa os produtos com licença não cancelada (`ConfiguracaoTenantAlterada`, US4): a unidade aparece ou some no CRM e no Bot em segundos. Nada muda na tela nem nas respostas.
