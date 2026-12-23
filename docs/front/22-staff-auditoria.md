# 22 — Staff: consulta de auditoria

Fontes: [spec 009](../superpowers/specs/2026-12-22-auditoria-e-credenciais-integracao-design.md), [contrato OpenAPI](../contratos/auditoria-api.openapi.yaml). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Credenciais: [21](21-staff-credenciais-integracao.md).

## Quando acontece

O staff abre a auditoria para saber **quem fez o quê, em qual empresa e quando**: uma credencial criada ou revogada, uma licença suspensa, um acesso desativado. A tela é só leitura; nada altera nem apaga registros.

Rota sugerida: **Auditoria** (`/auditoria`), e um atalho "Ver auditoria" nas telas de empresa que já filtra por `empresaId`. Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

Regras que a tela precisa conhecer:

- **A lista não traz `antes` nem `depois`**; só o detalhe traz. Isso mantém a lista leve.
- **Ordem**: do mais recente para o mais antigo.
- **`empresaId` é a empresa afetada pela ação** (a partir da 009). **Aviso na tela:** nos registros gravados antes da 009, a empresa do registro é a de quem fez a ação (para o staff, a Tarsys), não a afetada. Mostre uma nota fixa sob o filtro de empresa: "Registros anteriores à 009 mostram a empresa de quem fez a ação."
- **`usuarioId` pode ser nulo** (ação do sistema ou da chave do staff fora de produção); `usuarioNome` sempre vem. `ator` só vem preenchido se o registro tiver ator (hoje o Backoffice não grava).
- **Segredos nunca aparecem**: a auditoria das credenciais de integração não guarda o segredo.
- `entidade` é o nome técnico (ex.: `Gestao.Empresa`, `CredencialIntegracao`); `entidadeId` só filtra junto com `entidade`.

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Auditoria (empresa X, entidade CredencialIntegracao)
    F->>BO: GET /api/v1/auditoria?empresaId=X&entidade=CredencialIntegracao&pagina=1&tamanho=50
    BO-->>F: 200 { itens, total, pagina, tamanhoPagina }
    S->>F: Abre um registro
    F->>BO: GET /api/v1/auditoria/{id}
    BO-->>F: 200 (antes, depois, ator)
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Lista | `lista` / `vazia` / `carregando` | Filtros: empresa, entidade, id da entidade (habilita com a entidade), quem fez, período (`de`/`ate`). Colunas: quando (`ocorreuEm`, no fuso do staff), empresa, quem (`usuarioNome`), entidade, id, ação. Paginação (`total`). Vazia: "Nenhum registro para este filtro." |
| Lista | `nota-antiga` | Nota fixa: "Registros anteriores à 009 mostram a empresa de quem fez a ação, não a afetada." |
| Detalhe | `carregado` | Cabeçalho (quando, quem, ação, entidade, `correlationId` com botão copiar); `antes` e `depois` lado a lado como JSON formatado (texto vem como string: faça o parse; um dos dois pode ser nulo, ex.: em `Criado` não há `antes`); `ator` quando houver |
| Filtro inválido | `erro-campos` | Mensagem embaixo do campo |

## Endpoints

### `GET /api/v1/auditoria`

Filtros opcionais: `empresaId`, `entidade`, `entidadeId` (exige `entidade`), `usuarioId` (quem fez), `de`, `ate` (data e hora; `ate` não pode ser antes de `de`), `pagina` (≥ 1, padrão 1), `tamanho` (1 a 100, padrão 50).

```json
{
  "itens": [
    {
      "id": "0193d2b0-...", "ocorreuEm": "2026-12-22T14:03:11+00:00", "empresaId": "0193a100-...",
      "usuarioId": "0193a0f0-...", "usuarioNome": "Lucas Carlos", "entidade": "CredencialIntegracao",
      "entidadeId": "0193d2b0-...", "acao": "Revogado", "correlationId": "7f3c..."
    }
  ],
  "total": 2, "pagina": 1, "tamanhoPagina": 50
}
```

### `GET /api/v1/auditoria/{id}`

Os campos da lista mais `antes`, `depois` e `ator` (cada um é **JSON como texto** ou nulo).

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | `ate` antes de `de`; `tamanho` fora de 1 a 100; `pagina` menor que 1; `entidadeId` sem `entidade` | Mensagem embaixo do campo (`errors`) |
| 401 | `NAO_AUTORIZADO` | Sem acesso de staff | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Registro não existe | "Registro não encontrado." e volta à lista |

## Situação

- **[Definido na 009]** Lista paginada com filtros e detalhe implementados e testados; a empresa afetada é gravada nos registros novos.
- **[Em aberto]** Corrigir a empresa dos registros antigos (a 009 não reescreve histórico); exportação e tela do cliente para ver a auditoria: fora desta feature.
