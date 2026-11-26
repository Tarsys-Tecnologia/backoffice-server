# ADR-0006: 2FA por código no e-mail, obrigatório para cargos privilegiados

## Status
Aceita

## Data
2026-11-26

## Contexto
Administrador, Gerente e Staff Tarsys podem criar e desativar acessos e, no caso do staff, atuar em qualquer cliente. Uma senha vazada nesses cargos causa muito mais dano. Ao mesmo tempo, o público não está acostumado com aplicativo autenticador ([visão §2 e §7.3](../produto/visao-e-arquitetura.md)).

## Decisão
- 2FA por **código de 6 dígitos enviado por e-mail**, obrigatório para `Administrador`, `Gerente` e `StaffTarsys`. **[Lucas]**
- O código vale 10 minutos (`auth.codigoEmail.validadeMinutos`), aceita no máximo 5 tentativas e pode ser reenviado depois de 60 segundos. **[Lucas]**
- O código é pedido a cada novo login (sessão nova em `login.tarsys.com.br`). Sem "lembrar este computador" no MVP. **[Proposta]**
- O código nunca aparece em log nem fica no banco em texto claro (Art. XI).
- Aplicativo autenticador (TOTP) fica como evolução, recomendada primeiro para o staff. **[Proposta]**

## Alternativas consideradas
- **TOTP (aplicativo autenticador) já no MVP:** mais seguro, mas exige instalar app e criar um fluxo de recuperação quando o celular se perde.
- **SMS:** custo por mensagem e risco de troca de chip.
- **2FA opcional:** os cargos que mais precisam acabariam sem.

## Consequências
- (+) Nenhum app para instalar; quem tem cargo privilegiado já tem e-mail.
- (−) O login depende da entrega de e-mail (ADR-0007), e o e-mail é um fator mais fraco que o TOTP.

## Artigos da constituição relacionados
Art. IV, XI
