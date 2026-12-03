# 06 — Esqueci a senha e redefinição

Fontes: [visão §7.3, §7.7](../produto/visao-e-arquitetura.md). Comum: [00 — Referência](00-referencia-comum.md) (§3 CSRF, §5 erros, §6 limites).

## Quando acontece

A pessoa clica **Esqueci a senha** na tela de login (fluxo 02). Só funciona para quem tem **acesso ativo e e-mail confirmado** (o e-mail se confirma ao aceitar o convite, fluxo 04); o colaborador sem e-mail pede uma senha provisória ao gerente (fluxo 05).

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FL as Front de login
    participant BO as Backoffice
    participant E as E-mail
    P->>FL: código da empresa + usuário
    FL->>BO: POST /api/v1/autenticacao/esqueci-senha
    BO-->>FL: 202 (sempre, exista ou não)
    opt acesso existe e tem e-mail confirmado
        BO->>E: link https://login.tarsys.com.br/redefinir-senha?token=...
    end
    P->>FL: abre o link, nova senha
    FL->>BO: POST /api/v1/autenticacao/redefinir-senha
    alt link válido
        BO-->>FL: 204 (todas as sessões do acesso encerradas)
    else vencido ou usado
        BO-->>FL: 410 LINK_INVALIDO
    end
```

## Estados da tela

| Estado | Tela | O que aparece |
|---|---|---|
| `pedir` | `/esqueci-senha` | Campos **Código da empresa** e **Usuário** (o código vem preenchido se a pessoa já digitou no login), botão **Enviar link** |
| `enviado` | `/esqueci-senha` | Sempre: "Se este usuário tiver e-mail cadastrado, enviamos um link para criar uma senha nova. Ele vale 1 hora. Sem e-mail cadastrado? Peça uma nova senha ao seu gerente." Botão **Voltar para o login** |
| `formulario` | `/redefinir-senha?token=` | **Nova senha** e **Confirmar senha**, regras visíveis |
| `concluido` | `/redefinir-senha` | "Senha alterada. Você saiu de todos os produtos; entre com a nova senha." Botão **Entrar** |
| `link-invalido` | `/redefinir-senha` | "Este link venceu ou já foi usado." Botão **Pedir outro link** → estado `pedir` |
| `bloqueado-tempo` | ambas | Contagem do `Retry-After` |

## Passo a passo

1. `POST /esqueci-senha` → estado `enviado`, **sempre**, inclusive para usuário inexistente.
2. A pessoa abre o link `https://login.tarsys.com.br/redefinir-senha?token=<token>` (o endereço vem da configuração `Login:UrlRedefinirSenha`). A tela chama `GET /sessao` para o CSRF. Sem sessão, `regrasSenha` vem nulo: a tela mostra a regra geral (mínimo de 8 caracteres) e, se a empresa exigir mais, o `400 VALIDACAO` em `errors.novaSenha` diz o quê. O e-mail tem o assunto "Redefinição da sua senha Tarsys".
3. `POST /redefinir-senha` → estado `concluido`.

## Endpoints

### `POST https://login.tarsys.com.br/api/v1/autenticacao/esqueci-senha` **[Definido]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `codigoEmpresa` | string | sim | `^[A-Za-z0-9]{3,20}$` | `"EXEMPLO"` |
| `usuario` | string | sim | `^[a-z0-9._-]{3,30}$` | `"joana"` |

Resposta **202** sem corpo, sempre (salvo `VALIDACAO` de formato e 429), e nunca em menos de 300 ms, exista ou não o acesso, para o tempo não revelar quem existe **[Definido na 003, revisão]**. A tela mostra um indicador de carregamento.

### `POST https://login.tarsys.com.br/api/v1/autenticacao/redefinir-senha` **[Definido]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `token` | string | sim | O da URL, sem alterar | `"Q2ZESjhO..."` |
| `novaSenha` | string | sim | Regras de senha do fluxo 04 | `"lua-verde-praia"` |

Resposta **204** sem corpo. A senha muda, o link deixa de valer, o bloqueio por erros seguidos (fluxo 02) acaba e todas as sessões do acesso caem. Senha fora das regras → 400 e o link **continua** valendo.

## Erros e o que a tela faz

| `code` | HTTP | Onde | Tela |
|---|---|---|---|
| — (202) | 202 | `esqueci-senha` | Estado `enviado`. **Nunca** dizer "usuário não encontrado" nem "sem e-mail" |
| `VALIDACAO` | 400 | ambos | Mensagem no campo (formato, regras de senha, CSRF) |
| `MUITAS_TENTATIVAS` | 429 | ambos | Estado `bloqueado-tempo` |
| `LINK_INVALIDO` | 410 | `redefinir-senha` | Estado `link-invalido` |

```json
{
  "type": "https://tarsys.com.br/erros/LINK_INVALIDO",
  "title": "Link inválido",
  "status": 410,
  "instance": "/api/v1/autenticacao/redefinir-senha",
  "code": "LINK_INVALIDO",
  "correlationId": "req-3e4f"
}
```

## Sessão e tempos

| Regra | Valor | Situação |
|---|---|---|
| Validade do link | 1 h (fixa) | Definido |
| Uso do link | Único; um link novo invalida o anterior | Definido |
| Depois de redefinir | Todas as sessões do acesso, em todos os produtos, são encerradas; o bloqueio acaba | Definido (o evento `AcessoRevogado` para os produtos é da 004) |
| Pessoa bloqueada | Recebe o link normalmente | Definido |
| Limite por IP | `esqueci-senha` 5/min; `redefinir-senha` 10/min | Definido (00 §6) |

## Situação

**Definido e implementado na 003** (fase 9), com testes de integração (link no Mailpit, mesmo 202 sem acesso ou sem e-mail confirmado, vencido e substituído → 410, redefinir derruba as sessões e desbloqueia).
