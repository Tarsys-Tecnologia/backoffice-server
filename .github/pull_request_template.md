## O que muda

<!-- Uma ou duas frases. Feature: specs/NNN-nome/ -->

## Checklist (constituição)

- [ ] O teste foi escrito antes e falhou pelo motivo certo, com evidência na task (Art. VI)
- [ ] Build sem warnings e testes verdes, inclusive arquitetura e isolamento (Art. VI, XII)
- [ ] Contratos atualizados se mudaram: OpenAPI, `docs/contratos/` (claims, configuração, eventos, erros); CRM e Bot avisados (Art. VII)
- [ ] **Fluxos para o front atualizados em `docs/front/`** se algum endpoint, campo, erro, cookie, tempo ou tela mudou, no nível de detalhe do Art. VII; ou "nenhum fluxo afetado" explicado aqui (Art. VII)
- [ ] Migrações só aditivas, com o SQL revisado (Art. VIII)
- [ ] Nenhum pacote NuGet novo sem aprovação registrada neste PR (Art. IX)
- [ ] Nada sensível em log, erro ou texto claro (senha, código, token, link, segredo) (Art. XI)
- [ ] Se toca o módulo Identidade: checklist de segurança revisado (Art. XI, ADR-0012)
- [ ] ADR nova, se uma decisão mudou
- [ ] CI verde e aprovação do outro sócio (G6, G7)
