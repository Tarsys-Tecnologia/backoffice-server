# ADR-0013: Ambiente de homologação (Staging) no Render, plano gratuito

## Status
Aceita

## Data
2026-12-01

## Contexto
O outro sócio implementa o front do painel do staff e, depois, o front de login, e precisa de uma API online para isso, sem depender da máquina do Lucas. A constituição define a hospedagem como "VPS + Docker Compose; nada pago sem decisão do Lucas", mas a VPS ainda não existe ([spec 002](../../specs/002-cadastro-minimo-staff/spec.md), US6).

## Decisão
- O ambiente de homologação (`ASPNETCORE_ENVIRONMENT=Staging`) roda no **Render, plano gratuito**, num workspace próprio criado pelo Lucas: um web service a partir do `Dockerfile` do repositório e um Postgres. **[Lucas, 01/12]**
- Staging nunca guarda dado real de cliente. Segredos só nas variáveis de ambiente do Render. **[Proposta]**
- A chave provisória do staff vale em Staging até a 003; em Production, nunca. **[Lucas, 01/12]**
- Produção continua na VPS com Docker Compose (visão §11). O mesmo `Dockerfile` serve às duas.

## Alternativas consideradas
- **Render pago (Starter):** sem "dormir" e com banco permanente, mas custo mensal; fica para quando o gratuito atrapalhar.
- **VPS já agora:** é o destino final, mas exige contratar e configurar o servidor e o proxy antes de haver front para testar.
- **Só na máquina do Lucas:** o outro sócio não teria como testar sozinho.

## Consequências
- (+) O front começa já, contra uma API real, com HTTPS e custo zero.
- (−) A API "dorme" sem uso (primeira chamada lenta) e o Postgres gratuito expira: recriar o banco (dados de teste apenas) ou passar a pago.
- (−) Um provedor a mais para manter até a VPS. O `Dockerfile` evita prender o código ao Render.

## Artigos da constituição relacionados
Art. IX (stack: exceção registrada), Art. XI (segredos e chave provisória)
