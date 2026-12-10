# 12 — Staff: licenças das empresas

Fontes: [spec 002, US2](../../specs/002-cadastro-minimo-staff/spec.md), [contrato OpenAPI](../../specs/002-cadastro-minimo-staff/contracts/staff-api.openapi.yaml), [data-model](../../specs/002-cadastro-minimo-staff/data-model.md); [spec 004, US2](../../specs/004-contrato-com-produtos/spec.md) e [contrato do reenvio](../../specs/004-contrato-com-produtos/contracts/staff-produtos-api.openapi.yaml). Comum: [00 — Referência](00-referencia-comum.md) (§2.1 chave do staff, §5 erros). Empresa: [10 — Staff: empresas](10-staff-empresas.md). Planos e limites: [spec 007, US2](../../specs/007-planos-modulos-parametros/spec.md) e [16 — Staff: planos e módulos](16-staff-planos-e-modulos.md).

## Quando acontece

Depois de cadastrar a empresa, o staff registra o que ela contratou em cada produto vendido: **CRM** e **TarsysBot**. O Backoffice não é vendido e não recebe licença. A licença diz se a empresa pode usar o produto; a partir da spec 003 o login consulta a licença para deixar ou não entrar.

Regras que a tela precisa conhecer:

- **Uma licença não cancelada por produto** em cada empresa. Para trocar, cancele a atual e registre outra.
- **Plano** é um plano do catálogo do produto ([16](16-staff-planos-e-modulos.md)), escolhido pelo **código** (`BOT_INICIAL`). Na licença nova, só planos `Ativo`; na edição, o plano atual (mesmo arquivado) ou outro `Ativo`. **[007]**
- **Limites**: a licença usa os do plano. A **sobrescrita** (`limites`) troca só as chaves informadas, para esta licença (ex.: o plano dá 2 usuários e esta empresa ganha 3). Mostre os **limites efetivos** (`limitesEfetivos`) e as vagas usadas. **[007]**
- Trocar de plano, mudar a sobrescrita ou a validade avisa o produto (`ConfiguracaoTenantAlterada`): os módulos e limites novos valem em segundos. Baixar um limite não tira nada de ninguém: só a próxima liberação é recusada ([09](09-minha-empresa-gestao-de-acessos.md)). **[007]**
- `validaAte` vazio = sem fim. Se informado, precisa ser depois de `validaDe`.
- `Cancelada` é final: não volta e não pode ser editada.
- **O produto é avisado ao registrar** a licença (evento `TenantProvisionado`, só para o produto da licença): o CRM ou o Bot cria a empresa do lado dele, com o mesmo id e as mesmas unidades. A entrega é assíncrona, segundos depois do 201; a tela não espera por ela.
- **Reenviar provisionamento**: se o produto perdeu o aviso (ex.: estava fora do ar), o staff reenvia com os dados atuais. Só para licença `Trial` ou `Ativa` e empresa ativa.

Todas as chamadas levam `X-Chave-Staff` ([00 §2.1](00-referencia-comum.md)).

## Máquina de estados

```mermaid
stateDiagram-v2
    [*] --> Trial: registrar (status Trial)
    [*] --> Ativa: registrar (status Ativa)
    Trial --> Ativa: ativar
    Trial --> Suspensa: suspender
    Ativa --> Suspensa: suspender
    Suspensa --> Ativa: reativar
    Trial --> Cancelada: cancelar
    Ativa --> Cancelada: cancelar
    Suspensa --> Cancelada: cancelar
    Cancelada --> [*]
```

Qualquer outra ação responde **409 `CONFLITO`**. Mostre só os botões válidos para a situação atual:

| Situação | Botões |
|---|---|
| `Trial` | **Ativar**, **Suspender**, **Cancelar**, **Editar**, **Reenviar provisionamento** |
| `Ativa` | **Suspender**, **Cancelar**, **Editar**, **Reenviar provisionamento** |
| `Suspensa` | **Reativar**, **Cancelar**, **Editar** |
| `Cancelada` | nenhum (só leitura) |

## Diagrama

```mermaid
sequenceDiagram
    actor S as Staff Tarsys
    participant F as Front do staff
    participant BO as Backoffice
    S->>F: Nova licença (na empresa)
    F->>BO: POST /api/v1/empresas/{id}/licencas
    alt registrada
        BO-->>F: 201 { id } + Location
    else já há licença não cancelada do produto
        BO-->>F: 409 CONFLITO
    else BACKOFFICE ou plano arquivado
        BO-->>F: 422 REGRA_NEGOCIO
    else plano inexistente no produto, limites fora do catálogo
        BO-->>F: 400 VALIDACAO (errors.plano, errors["limites.MaxXxx"])
    end
    Note over BO: na mesma transação, TenantProvisionado v2 para o produto da licença (entregue em segundos)
    S->>F: Reenviar provisionamento (licença Trial ou Ativa)
    F->>BO: POST /api/v1/empresas/{id}/produtos/{produto}/provisionar
    alt gravado
        BO-->>F: 202 { eventId }
    else empresa desativada ou sem licença Trial/Ativa do produto
        BO-->>F: 422 REGRA_NEGOCIO
    end
    S->>F: Suspender / Reativar / Ativar / Cancelar
    F->>BO: POST /api/v1/licencas/{id}/{acao}
    BO-->>F: 204 ou 409 CONFLITO
    S->>F: Editar (prorrogar trial)
    F->>BO: PUT /api/v1/licencas/{id} (com versao)
    BO-->>F: 204 ou 409 CONFLITO (alterada por outra pessoa)
```

## Estados da tela

| Tela | Estado | O que aparece |
|---|---|---|
| Licenças da empresa | `lista` / `vazia` | Uma linha por licença: produto, plano, situação (selo colorido), validade (`01/12/2026 a 31/01/2027` ou "sem fim"). Botão **Nova licença** desabilitado para o produto que já tem licença não cancelada |
| Nova licença | `editando` / `enviando` / `erro-campos` | Produto (CRM ou TarsysBot), plano (seleção dos `Ativo` do produto: `GET /api/v1/planos?produto=&situacao=Ativo`), situação inicial (Trial ou Ativa), início, fim (opcional), limites próprios (opcional: os quatro do catálogo com o valor do plano como placeholder) |
| Editar | `editando` / `enviando` / `conflito-versao` | Plano (o atual, mesmo arquivado, ou outro `Ativo`), fim da validade e limites próprios. Mostre os limites efetivos e as vagas usadas (`vagasUsadas` vem do [09](09-minha-empresa-gestao-de-acessos.md); no staff, conte pelos acessos do [13](13-staff-acessos.md)). Em 409 de versão: "Esta licença foi alterada por outra pessoa. Recarregue para ver a versão atual." com botão **Recarregar** |
| Ação | `confirmar` | Cancelar pede confirmação: "Cancelar a licença do CRM? Não dá para desfazer." Suspender: "A empresa perde o acesso ao CRM até ser reativada." Reenviar provisionamento: "Reenviar os dados da empresa para o CRM?" |
| Reenviar provisionamento | `enviando` / `enviado` / `erro` | Em 202: aviso "Dados reenviados para o CRM." O `eventId` da resposta é para suporte (pode ir num detalhe ou no log do navegador). Desabilitado com a empresa desativada |

Datas: a API usa ISO 8601 com fuso (`2026-12-01T00:00:00-03:00`). Mostre no fuso da empresa (`fusoHorario`).

## Endpoints

### `POST /api/v1/empresas/{id}/licencas`

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `produto` | string | sim | `CRM` ou `TARSYSBOT`. `BACKOFFICE` → 422 | `"CRM"` |
| `plano` | string | sim | código de um plano `Ativo` do produto **[007]** | `"BOT_INICIAL"` |
| `status` | string | sim | `Trial` ou `Ativa` | `"Trial"` |
| `validaDe` | date-time | sim | ISO 8601 | `"2026-12-01T00:00:00-03:00"` |
| `validaAte` | date-time \| null | não | depois de `validaDe`; `null` = sem fim | `"2027-01-31T23:59:59-03:00"` |
| `limites` | objeto \| null | não | sobrescrita: chaves do catálogo (`MaxUsuarios`, `MaxUnidades`, `MaxInstancias`, `MaxMensagensMes`), inteiros ≥ 0 **[007]** | `{ "MaxUsuarios": 3 }` |

```json
{ "produto": "CRM", "plano": "PILOTO", "status": "Trial", "limites": { "MaxUsuarios": 3 },
  "validaDe": "2026-12-01T00:00:00-03:00", "validaAte": "2027-01-31T23:59:59-03:00" }
```

Resposta **201** com `Location: /api/v1/licencas/{id}` e `{ "id": "0193a1c4-..." }`.

### `PUT /api/v1/licencas/{id}`

| Campo | Tipo | Obrigatório | Validação |
|---|---|---|---|
| `plano` | string | sim | código: o atual (mesmo arquivado) ou um `Ativo` do produto **[007]** |
| `validaAte` | date-time \| null | sim (pode ser `null`) | depois de `validaDe` da licença |
| `limites` | objeto \| null | não | sobrescrita **completa**: chave ausente = vale o plano; `{}` ou `null` = sem sobrescrita **[007]** |
| `versao` | string | sim | A `versao` da licença no detalhe da empresa (`GET /api/v1/empresas/{id}`). Número em texto |

```json
{ "plano": "PILOTO_ESTENDIDO", "validaAte": "2027-03-31T23:59:59-03:00", "limites": { "MaxUsuarios": 3 }, "versao": "1234" }
```

Resposta **204**. Mande sempre a `versao` lida: se outra pessoa salvou antes, a resposta é 409 e nada muda.

### `POST /api/v1/licencas/{id}/{acao}`

`acao`: `ativar`, `suspender`, `reativar` ou `cancelar`. Sem corpo. Resposta **204**.

### Cobrança na licença **[Definido na 008]**

- **Ativação paga**: registrar já `Ativa` ou ativar uma licença com mensalidade > 0 exige CPF/CNPJ na empresa (sem ele, **422 `REGRA_NEGOCIO`** com `errors.documento`: leve o staff ao cadastro da empresa, [10](10-staff-empresas.md)). A ativação grava o dia de vencimento (o dia de hoje) e gera a **primeira fatura** (vencimento hoje + `cobranca.diasPrimeiroVencimento`, padrão 3 dias).
- **Leitura** (`GET /api/v1/empresas/{id}`, `licencas[]`): `proximoVencimento` (nulo = sem ciclo de cobrança), `isenta`, `isentaAte` e `motivoSuspensao` (`Staff` ou `Inadimplencia`). Mostre "Suspensa por falta de pagamento" quando `Inadimplencia`: ela volta sozinha quando a fatura é paga; a suspensa pelo staff só volta pelo staff.
- **Prévia da mensalidade**, **Iniciar cobrança** (licença Ativa antiga, sem `proximoVencimento`): [18](18-staff-precos-e-extras.md). **Isenção** e faturas da licença: [19](19-staff-faturas.md).
- **Reativar** uma licença suspensa pelo staff não cobra os meses parados: o próximo vencimento pula para o primeiro dia de vencimento de hoje em diante.

### `POST /api/v1/empresas/{id}/produtos/{produto}/provisionar`

`produto`: `CRM` ou `TARSYSBOT`. Sem corpo. Reenvia o `TenantProvisionado` com os dados atuais da empresa (unidades, licença, módulos); a ação fica na auditoria.

Resposta **202**:

```json
{ "eventId": "0193b2d5-6f1e-7c3a-9a10-2b4c6d8e0f12" }
```

202 quer dizer "gravado para entrega": o produto recebe em segundos. Se a entrega falhar de vez, o evento aparece em **Entregas com falha** (fluxo 14, spec 004 US6).

## Erros

Formato ProblemDetails ([00 §5](00-referencia-comum.md)).

| Status | `code` | Quando | O que a tela faz |
|---|---|---|---|
| 400 | `VALIDACAO` | Campo fora das regras (ex.: `validaAte` antes de `validaDe`, `status` Suspensa no registro, `versao` não numérica, `acao` desconhecida, `produto` do reenvio diferente de `CRM`/`TARSYSBOT`). `errors` traz os campos | Mensagem embaixo do campo |
| 401 | `NAO_AUTORIZADO` | Chave do staff ausente ou errada, ou produção | Faixa no topo |
| 404 | `NAO_ENCONTRADO` | Empresa ou licença não existe | "Não encontrada." e volta para a lista |
| 409 | `CONFLITO` | Já há licença não cancelada do produto; transição inválida (ex.: reativar uma cancelada); licença cancelada editada; `versao` desatualizada | Use o `detail` na mensagem; em versão desatualizada, ofereça **Recarregar** |
| 400 | `VALIDACAO` | Plano que não existe no produto (`errors.plano`); limite fora do catálogo ou negativo (`errors["limites.MaxXxx"]`) **[007]** | Mensagem no campo |
| 422 | `REGRA_NEGOCIO` | Licença paga sem CPF/CNPJ na empresa (`errors.documento`) **[008]**; plano arquivado na licença nova ou na troca de plano **[007]**; licença para `BACKOFFICE`; reenvio com a empresa desativada ou sem licença `Trial`/`Ativa` do produto | Não ofereça o Backoffice na lista de produtos; mostre **Reenviar provisionamento** só nas situações da tabela acima e use o `detail` na mensagem |

```json
{
  "type": "https://tarsys.com.br/erros/CONFLITO",
  "title": "Conflito",
  "status": 409,
  "detail": "Não é possível reativar uma licença Cancelada.",
  "instance": "/api/v1/licencas/0193a1c4-0000-7000-8000-000000000000/reativar",
  "code": "CONFLITO",
  "correlationId": "01a231c6d18978d5ad202281f6e177b4"
}
```

## Situação

- **[Definido]** Registrar, editar e mudar situação: implementados e testados na spec 002 (US2).
- **[Definido]** A leitura (com `versao`) vem no detalhe da empresa, `GET /api/v1/empresas/{id}` ([10](10-staff-empresas.md)).
- **[Spec 003]** O login passa a recusar a entrada em produto sem licença `Trial` ou `Ativa` válida.
- **[Definido na 004]** Aviso ao produto no registro e **Reenviar provisionamento**: implementados e testados (US2), com o receptor no formato do CRM conferindo assinatura e schema `TenantProvisionado.v2`.
- **[Definido na 007]** Plano do catálogo (por código), sobrescrita de limites, `planoId`, `planoNome`, `limites` e `limitesEfetivos` na leitura (detalhe da empresa, [10](10-staff-empresas.md)). A migração ligou cada licença antiga a um plano legado com o código derivado do texto (ex.: "Plano Básico 2" → `PLANO_BASICO_2`), com todos os módulos e sem limites.
- **[Definido na 004]** Editar, ativar, suspender, reativar e cancelar avisam só o produto da licença (`ConfiguracaoTenantAlterada`, US4), inclusive no cancelamento: o produto corta ou libera o acesso em segundos. Nada muda na tela nem nas respostas.
