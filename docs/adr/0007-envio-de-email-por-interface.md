# ADR-0007: Envio de e-mail por interface, com Gmail em desenvolvimento e Brevo em produção

## Status
Aceita

## Data
2026-11-26

## Contexto
O código de 2FA, o convite e a redefinição de senha dependem de e-mail que chegue rápido e fora do spam. Hoje a Tarsys só tem uma conta Gmail, e o domínio `tarsys.com.br` ainda vai ser registrado ([visão §3 e §4.4](../produto/visao-e-arquitetura.md)).

## Decisão
- Todo envio passa pela interface `IEnvioEmail`. O provedor é escolhido por configuração, sem mudar código. **[Proposta, aceita em 26/11]**
- Gmail (SMTP) em desenvolvimento; **Brevo** em produção; Amazon SES se o volume crescer. **[Proposta, aceita em 26/11]**
- Remetente `nao-responda@tarsys.com.br`, com SPF, DKIM e DMARC configurados no domínio. **[Proposta]**
- Os preços citados no estudo foram de memória: confirmar antes de contratar.

## Alternativas consideradas
- **Firebase:** só envia e-mail para usuários do Firebase Auth; a extensão de e-mail exige outro provedor por trás.
- **Gmail em produção:** limite de ~500 por dia, remetente `@gmail.com`, e o código de segurança tende a cair no spam.
- **SMTP próprio na VPS:** custo zero, mas cai no spam.
- **SES desde já:** o mais barato em volume, mas exige conta AWS e sair do modo de teste.

## Consequências
- (+) Trocar de provedor é só configuração; o plano grátis do Brevo (~300 por dia) cobre o piloto.
- (−) Mais um cadastro externo, e o envio em produção depende do domínio com SPF, DKIM e DMARC.

## Artigos da constituição relacionados
Art. IX, XI
