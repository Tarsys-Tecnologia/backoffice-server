# 02 — Login com código da empresa, usuário e senha

Fontes: [visão §7.1, §7.3, §7.7](../produto/visao-e-arquitetura.md), [ADR-0005](../adr/0005-login-por-codigo-da-empresa-e-pessoa-separada-de-acesso.md). Comum: [00 — Referência](00-referencia-comum.md) (§2 cookies, §3 CSRF, §5 erros, §6 limites).

## Quando acontece

O authorize mandou a pessoa para `https://login.tarsys.com.br/entrar?retorno=<authorize>` (fluxo 01), porque não há sessão em `login.tarsys.com.br`.

## Diagrama

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant FL as Front de login
    participant BO as Backoffice
    FL->>BO: GET /api/v1/autenticacao/sessao
    BO-->>FL: 200 { autenticado:false, etapa:null, csrf } + cookie tarsys.csrf
    P->>FL: código da empresa, usuário, senha
    FL->>BO: POST /api/v1/autenticacao/entrar (X-CSRF-TOKEN)
    alt credenciais corretas
        BO-->>FL: 200 { etapa } + cookie tarsys.sessao
        alt etapa = Concluido
            FL->>BO: navega para retorno (/connect/authorize)
        else etapa = CodigoEmail
            Note over FL: fluxo 03
        else etapa = TrocarSenha
            Note over FL: fluxo 05
        end
    else qualquer recusa
        BO-->>FL: 401 CREDENCIAIS_INVALIDAS (mesmo tempo de resposta)
    end
```

## Estados da tela

| Estado | O que aparece |
|---|---|
| `carregando` | Indicador enquanto chama `GET /sessao` |
| `formulario` | Campos **Código da empresa**, **Usuário**, **Senha** (com mostrar/ocultar), botão **Entrar**, link **Esqueci a senha** |
| `enviando` | Botão desabilitado com indicador; campos travados |
| `erro-credenciais` | Mensagem genérica acima do formulário; senha limpa; foco na senha; código e usuário mantidos |
| `bloqueado-tempo` | Botão desabilitado com contagem do `Retry-After` |
| `entrou` | Sem `retorno`: "Você entrou como <nome>." com links para os produtos, "Minha empresa" e **Sair** (passo a passo) |
| `erro` | Mensagem de 500 / rede com **Tentar de novo** |

Sugestão: lembrar o **código da empresa** neste navegador (em `localStorage`, só o código, nunca usuário ou senha) para não digitar toda vez. **[Proposta]**

## Passo a passo

1. Ao abrir `/entrar`, chamar `GET /api/v1/autenticacao/sessao`.
   - `autenticado: true` e `etapa: null` → já está logado: navegar para o `retorno`.
   - `etapa` = `CodigoEmail` ou `TrocarSenha` → ir direto para a tela da etapa (fluxo 03 ou 05).
   - Senão → estado `formulario`.
2. Validar os campos na tela (formatos abaixo) antes de enviar.
3. `POST /api/v1/autenticacao/entrar`. Conforme `etapa`: `Concluido` → navegar para `retorno`; `CodigoEmail` → fluxo 03; `TrocarSenha` → fluxo 05.
4. Recarregar a página em qualquer etapa repete o passo 1.

**Sem `retorno`** (a pessoa abriu `/entrar` direto, ou veio do **Entrar** depois de ativar o convite ou redefinir a senha): ao chegar em `Concluido`, ou no passo 1 com `autenticado: true`, o front mostra o estado `entrou`: "Você entrou como <nome> (<codigoEmpresa>)." com links fixos para os produtos (CRM, Bot), para a área "Minha empresa" e o botão **Sair** (fluxo 08). Cada link abre o front do produto, que faz o fluxo 01 e passa direto, sem tela, porque a sessão já existe. Se o produto não estiver liberado para a pessoa, o produto recebe `access_denied` (fluxo 01). O front de login **não** sabe quais produtos a pessoa tem (o `GET /sessao` não diz). **[Lucas, 06/12]**
- O `retorno` só é usado se começar com `/connect/authorize?` (fluxo 01, passo 3); qualquer outro valor é tratado como "sem `retorno`".

## Endpoints

### `GET https://login.tarsys.com.br/api/v1/autenticacao/sessao` **[Definido na 003]**

Headers: `Accept: application/json`; `credentials: "include"`. Sem CSRF.

Resposta 200:

| Campo | Tipo | Sempre | Descrição |
|---|---|---|---|
| `autenticado` | boolean | sim | `true` só com sessão completa |
| `etapa` | `"CodigoEmail"` \| `"TrocarSenha"` \| `null` | sim | Etapa que falta na sessão parcial; `null` se não há sessão ou está completa |
| `nome` | string \| null | sim | Nome da pessoa, com sessão (parcial ou completa) |
| `usuario` | string \| null | sim | Usuário do acesso, com sessão |
| `codigoEmpresa` | string \| null | sim | Código da empresa (maiúsculas), com sessão |
| `emailMascarado` | string \| null | sim | Ex.: `j•••@exemplo.com.br`, só na etapa `CodigoEmail` |
| `regrasSenha` | `{ tamanhoMinimo: int, tamanhoMaximo: int }` \| null | sim | Regras de senha da empresa, com sessão (usado na troca de senha, fluxo 05). Sem sessão, `null` |
| `csrf` | string | sim | Token para o header `X-CSRF-TOKEN` |

```json
{ "autenticado": false, "etapa": null, "nome": null, "usuario": null, "codigoEmpresa": null, "emailMascarado": null, "regrasSenha": null, "csrf": "CfDJ8Jx2..." }
```

**CSRF:** o mesmo `csrf` serve para todas as chamadas da tela, inclusive depois do `entrar`; não precisa buscar de novo a cada `POST`. Ele vale junto com o cookie `tarsys.csrf` do mesmo navegador. Se algum `POST` responder 400 com `errors.csrf` (cookie apagado, outra aba, outro navegador), chamar `GET /sessao` de novo e repetir **uma** vez.

### `POST https://login.tarsys.com.br/api/v1/autenticacao/entrar` **[Definido]**

Headers: `Content-Type: application/json`, `X-CSRF-TOKEN: <csrf>`; `credentials: "include"`.

| Campo | Tipo | Obrigatório | Validação | Exemplo |
|---|---|---|---|---|
| `codigoEmpresa` | string | sim | 3 a 20 letras e dígitos (`^[A-Za-z0-9]{3,20}$`); maiúsculas e minúsculas são iguais | `"exemplo"` |
| `usuario` | string | sim | 3 a 30 caracteres: minúsculas, dígitos, `.`, `-`, `_` (`^[a-z0-9._-]{3,30}$`); a tela converte para minúsculas antes de enviar | `"joana"` |
| `senha` | string | sim | 1 a 128 caracteres (na tela, só "obrigatório": a regra de força vale para criar senha, não para entrar) | `"••••••••"` |

Validações de formato: **[Definido na 003]** (visão §7.1). Fora do formato → 400 `VALIDACAO` com o campo em `errors` (isso não revela se o acesso existe).

```http
POST /api/v1/autenticacao/entrar
Content-Type: application/json
X-CSRF-TOKEN: CfDJ8Jx2...

{ "codigoEmpresa": "exemplo", "usuario": "joana", "senha": "minha senha" }
```

Resposta 200 + `Set-Cookie: tarsys.sessao=...; HttpOnly; Secure; SameSite=Lax; Path=/`:

| Campo | Tipo | Valores |
|---|---|---|
| `etapa` | string | `"Concluido"`, `"CodigoEmail"`, `"TrocarSenha"` |
| `emailMascarado` | string \| null | Só na etapa `CodigoEmail`: para onde foi o código (ex.: `j•••@exemplo.com.br`) |
| `reenvioEmSegundos` | int \| null | Só na etapa `CodigoEmail`: segundos até liberar o **Reenviar** (60) |

```json
{ "etapa": "CodigoEmail", "emailMascarado": "j•••@exemplo.com.br", "reenvioEmSegundos": 60 }
```

```json
{ "etapa": "Concluido", "emailMascarado": null, "reenvioEmSegundos": null }
```

## Erros e o que a tela faz

| `code` | HTTP | Quando | Tela |
|---|---|---|---|
| `CREDENCIAIS_INVALIDAS` | 401 | Empresa inexistente, usuário inexistente, senha errada, acesso desativado ou bloqueado | Estado `erro-credenciais`: "Código da empresa, usuário ou senha incorretos." **Sempre esta mensagem**; nunca dizer qual campo errou |
| `VALIDACAO` | 400 | Campo vazio ou fora do formato; CSRF ausente (`errors.csrf`) | Mensagem por campo; se for `csrf`, recarregar `GET /sessao` e reenviar uma vez |
| `MUITAS_TENTATIVAS` | 429 | Limite por IP ([00 §6](00-referencia-comum.md#6-limite-de-tentativas-429)) | Estado `bloqueado-tempo` com `Retry-After` |
| `ENVIO_EMAIL_FALHOU` | 422 | Senha certa, mas o e-mail com o código (fluxo 03) não saiu: o servidor de e-mail recusou ou não respondeu | "Não conseguimos enviar o código agora. Tente de novo em instantes." Manter o formulário preenchido (menos a senha) |
| `ERRO_INTERNO` | 500 | — | "Não foi possível entrar agora. Código: <correlationId>" |

```json
{
  "type": "https://tarsys.com.br/erros/CREDENCIAIS_INVALIDAS",
  "title": "Credenciais inválidas",
  "status": 401,
  "instance": "/api/v1/autenticacao/entrar",
  "code": "CREDENCIAIS_INVALIDAS",
  "correlationId": "req-91bc"
}
```

- Depois de `auth.bloqueio.tentativas` (5) erros seguidos, a pessoa fica bloqueada por `auth.bloqueio.minutos` (15). A resposta **continua** `CREDENCIAIS_INVALIDAS` (a tela não sabe do bloqueio, de propósito), e quem tem e-mail recebe um aviso. **[Definido]**
- Texto de ajuda abaixo do formulário: "Esqueceu a senha? Se você não tem e-mail cadastrado, peça uma nova senha ao seu gerente." **[Proposta]**

## Sessão e tempos

| Item | Valor |
|---|---|
| Sessão parcial (falta etapa) | Não serve para o authorize (volta para o front de login). Validade: a do código do e-mail (10 min) **[Spec 003, fases 4 e 7]** |
| Sessão completa | Ocioso e máximo do cargo (fluxo 07) |
| Bloqueio por erros seguidos | `auth.bloqueio.tentativas` = 5, `auth.bloqueio.minutos` = 15 |

## Situação

**Definido e implementado na 003** (fase 3): `GET /sessao`, `entrar` com CSRF, cookie `tarsys.sessao` (`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, sem prazo: some ao fechar o navegador; quem manda é a sessão no servidor) e `CREDENCIAIS_INVALIDAS` para qualquer recusa. Fase 8: bloqueio por erros seguidos (a senha é conferida mesmo bloqueada, para o tempo de resposta não denunciar o bloqueio; o aviso por e-mail tem o assunto "Seu acesso Tarsys foi bloqueado por alguns minutos"), limite por IP (429 com `Retry-After`) e tempo de resposta igual para todas as recusas, medido em teste.
