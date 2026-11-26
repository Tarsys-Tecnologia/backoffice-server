# 04 — Primeiro acesso por convite

Fontes: [visão §7.3, §7.8](../produto/visao-e-arquitetura.md). Comum: [00 — Referência](00-referencia-comum.md) (§3 CSRF, §5 erros, §6 limites).

## Quando acontece

Alguém criou um acesso **com e-mail**: o staff criou o primeiro Administrador da empresa; o Administrador criou um Gerente; um Gerente ou Administrador criou um Colaborador com e-mail (fluxo 09). O acesso nasce `Pendente` e o Backoffice envia um **convite** com link de uso único. **[Proposta]**

## Diagrama

```mermaid
sequenceDiagram
    actor A as Quem criou o acesso
    actor P as Pessoa convidada
    participant FL as Front de login
    participant BO as Backoffice
    A->>BO: POST /api/v1/acessos (com e-mail) — fluxo 09
    BO->>P: e-mail com https://login.tarsys.com.br/ativar?token=...
    P->>FL: abre o link
    FL->>BO: GET /api/v1/autenticacao/convites/{token}
    alt convite válido
        BO-->>FL: 200 { codigoEmpresa, usuario, nome, regrasSenha }
        P->>FL: nova senha + confirmação
        FL->>BO: POST /api/v1/autenticacao/ativar
        BO-->>FL: 204 (acesso Ativo, e-mail confirmado)
        FL->>FL: "Senha criada" → fluxo 02 com código e usuário preenchidos
    else vencido ou usado
        BO-->>FL: 410 LINK_INVALIDO
    end
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `verificando` | Indicador enquanto consulta o convite |
| `formulario` | "Olá, Carlos. Crie sua senha." Mostra **Código da empresa** e **Usuário** em destaque, só leitura, com o texto "Guarde estes dados: você vai usá-los para entrar." Campos **Nova senha** e **Confirmar senha** com as regras visíveis (marcadas conforme a pessoa digita) |
| `enviando` | Botão desabilitado |
| `concluido` | "Senha criada." Botão **Entrar** → fluxo 02 com código e usuário preenchidos |
| `link-invalido` | "Este convite venceu ou já foi usado. Peça um novo a quem criou o seu acesso." |

## Passo a passo

1. A rota `https://login.tarsys.com.br/ativar?token=<token>` **[Proposta]** lê o `token` da URL e chama `GET /convites/{token}`.
2. Mostra os dados e o formulário com as regras de senha que vieram na resposta.
3. Confere na tela que as duas senhas são iguais e cumprem as regras; `POST /ativar`.
4. Sucesso → estado `concluido`. A pessoa entra pelo fluxo 02 e, como tem e-mail confirmado, passa pelo código (fluxo 03) se o cargo exigir. Entrar direto depois de ativar: **[Spec 003]**.

## Endpoints

### `GET https://login.tarsys.com.br/api/v1/autenticacao/convites/{token}` **[Proposta, Spec 003]**

Sem CSRF. `token` na rota, codificado com `encodeURIComponent`.

Resposta 200:

| Campo | Tipo | Descrição |
|---|---|---|
| `codigoEmpresa` | string | Em maiúsculas. Ex.: `EXEMPLO` |
| `usuario` | string | Ex.: `carlos` |
| `nome` | string | Nome da pessoa |
| `regrasSenha.tamanhoMinimo` | int | Valor de `auth.senha.tamanhoMinimo` para a empresa (8 por padrão) |
| `regrasSenha.tamanhoMaximo` | int | 128 **[Proposta]** |
| `validaAte` | string (date-time UTC) | Fim da validade do convite |

```json
{
  "codigoEmpresa": "EXEMPLO",
  "usuario": "carlos",
  "nome": "Carlos Lima",
  "regrasSenha": { "tamanhoMinimo": 8, "tamanhoMaximo": 128 },
  "validaAte": "2026-12-04T15:00:00Z"
}
```

### `POST https://login.tarsys.com.br/api/v1/autenticacao/ativar` **[Definido o endpoint; corpo Proposta]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `token` | string | sim | O da URL, sem alterar | `"Q2ZESjhO..."` |
| `novaSenha` | string | sim | Regras de senha (abaixo) | `"lua-verde-praia"` |

A confirmação de senha é só da tela: **não** vai no corpo. Resposta **204** sem corpo.

**Regras de senha** (validar na tela e esperar a mesma validação do back) **[Proposta, visão §7.3]**:
- no mínimo `regrasSenha.tamanhoMinimo` caracteres e no máximo `regrasSenha.tamanhoMaximo`;
- diferente do nome de usuário (sem diferenciar maiúsculas);
- fora da lista de senhas muito comuns (só o back confere; a tela mostra o erro que voltar);
- sem exigência de símbolo, número ou maiúscula.

## Erros e o que a tela faz

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `LINK_INVALIDO` | 410 | Convite vencido, já usado, ou token inexistente | Estado `link-invalido` |
| `VALIDACAO` | 400 | Senha fora das regras (`errors.novaSenha`), CSRF ausente | Mensagem no campo **Nova senha**, com o texto que veio em `errors` |
| `MUITAS_TENTATIVAS` | 429 | Limite por IP | Contagem do `Retry-After` |

```json
{
  "type": "https://tarsys.com.br/erros/VALIDACAO",
  "title": "Dados inválidos",
  "status": 400,
  "instance": "/api/v1/autenticacao/ativar",
  "code": "VALIDACAO",
  "correlationId": "req-0c1d",
  "errors": { "novaSenha": ["Esta senha é muito comum. Escolha outra."] }
}
```

## Sessão e tempos

| Regra | Valor |
|---|---|
| Validade do convite | `auth.convite.validadeHoras` = 72 h |
| Uso | Único: depois de ativar, o link responde `LINK_INVALIDO` |
| Reenviar convite | Quem criou o acesso, no fluxo 09 (`POST /api/v1/acessos/{id}/reenviar-convite`); o link anterior deixa de valer **[Proposta]** |

## Situação

**[Proposta]**. `GET /convites/{token}`, rota `/ativar` e entrada automática depois de ativar: **[Spec 003]**.
