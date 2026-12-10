# Quickstart: validar a 008

## Automático

```powershell
dotnet build -warnaserror
dotnet format --verify-no-changes
dotnet test
```

Nenhum teste chama a internet: o `GatewayPagamentoFalso` substitui o Mercado Pago (research R5) e o relógio é um `FakeTimeProvider`.

Os testes que provam a feature (nomes em [tasks.md](tasks.md)):

- **"Pronto quando" (FR-026):** preço em `BOT_INICIAL` e no extra `MaxInstancias`; a licença Bot do piloto com um número extra gera a fatura do ciclo com dois itens; o Administrador pede o Pix, o falso "paga" e manda o aviso assinado → fatura `Paga`, e-mail na fila. Em outra empresa, a fatura vence, passa a tolerância e a licença fica `Suspensa` (o receptor do Bot recebe `ConfiguracaoTenantAlterada` e a configuração mostra `Suspensa`); a baixa manual do staff reativa.
- **Mensalidade (FR-003, Q3):** unitários da função pura (excedente, sem preço, ilimitado, abaixo do plano, módulo por exceção).
- **Ciclo (FR-005, FR-006, Q4, Q5, Q6):** unitários de datas (29–31, fuso) e integração: ativação paga gera a primeira fatura; processo diário gera uma por ciclo, mesmo rodando duas vezes ou em paralelo; suspensa não gera.
- **Aviso (FR-010, FR-011, SC-003):** assinatura válida, inválida, velha e ausente; repetição; valor diferente; order desconhecida.
- **Inadimplência (FR-014–FR-016, SC-004):** bordas da tolerância no fuso da empresa; suspensão por inadimplência volta com o pagamento; suspensão do staff não volta.
- **Isolamento (Art. II):** Administrador de outra empresa recebe 404; Gerente e Colaborador recebem 403.
- **Migração:** sobe, confere (seed `cobranca.*`, licença suspensa com motivo `Staff`), desce, sobe.
- **Contrato (FR-024):** rotas de [`contracts/cobranca-api.openapi.yaml`](contracts/cobranca-api.openapi.yaml) contra o OpenAPI gerado.
- **Sem regressão (SC-005):** a suíte da 001–007 continua verde.

## Manual, na homologação

Depende do Lucas: conta do Mercado Pago, credenciais **de teste** e as variáveis no Render ([research R15](research.md#r15-configuração-e-segredos-proposta)). Eu só oriento; não crio conta nem chamo o Mercado Pago.

1. No painel do Mercado Pago (teste), registrar a URL do aviso `https://<api de homologação>/api/v1/integracao/mercadopago/avisos` (tópico order) e copiar a assinatura secreta para `MercadoPago__SegredoAviso`.
2. Pôr `MercadoPago__AccessToken` (teste), `MercadoPago__UrlAviso`, `Cobranca__Ativa=true` e acrescentar `backoffice.financeiro` em `Oidc__Clientes__conta-web__Escopos`.
3. Pelo Scalar (staff): preço no plano, extras, `POST /api/v1/licencas/{id}/cobranca/iniciar` com o primeiro vencimento de hoje + 1 numa empresa de teste com documento.
4. Esperar o ciclo do worker (ou reiniciar o serviço) e ver a fatura em `GET /api/v1/faturas`.
5. Com o token do Administrador da empresa de teste: `POST /api/v1/empresa/faturas/{id}/pix`; pagar com o usuário de teste do Mercado Pago; conferir a fatura `Paga`.
6. Numa fatura de teste, prorrogar para o passado não é aceito; cancelar e dar baixa manual funcionam e ficam na auditoria.
