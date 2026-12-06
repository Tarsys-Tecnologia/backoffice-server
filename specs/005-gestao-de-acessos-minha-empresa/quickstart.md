# Quickstart: validar a 005

## Automático

```powershell
dotnet build -warnaserror
dotnet format --verify-no-changes
dotnet test
```

Os testes que provam a feature (nomes em [tasks.md](tasks.md)):

- **"Pronto quando" (FR-021):** o Administrador cria um Gerente; o Gerente cria um Colaborador sem e-mail, gera a senha provisória, o colaborador entra e troca a senha, o Gerente o desativa; o Gerente tenta criar outro Gerente e recebe `CARGO_NAO_PERMITIDO`.
- **Isolamento (FR-020):** a tabela "ator × rota × alvo" responde 404 fora do alcance, sem mudar nada no banco.
- **Contrato (FR-019):** rotas e métodos de [`contracts/minha-empresa-api.openapi.yaml`](contracts/minha-empresa-api.openapi.yaml) iguais aos do OpenAPI gerado.
- **Staff sem regressão (SC-004):** os testes da 003 e da 004 continuam verdes.

## Manual, na homologação (sem front)

O token do `conta-web` só sai pelo fluxo do navegador (authorize com o front de login), então a área "Minha empresa" só é testada à mão quando houver um front no `Oidc__Clientes__conta-web__RedirectUris__0`. Até lá, a prova é a automática. Com o front:

1. No Render: variáveis do cliente `conta-web` (`Tipo = publico`, `RedirectUris__0`, `PostLogoutRedirectUris__0`, `Origens__0`, `Escopos__0 = backoffice.acessos`), como na [doc do Render, seção 6](../../docs/processo/homologacao-render.md#6-testar-o-login-sem-front).
2. O staff cria a empresa do piloto e o Administrador dela ([fluxo 13](../../docs/front/13-staff-acessos.md)).
3. O Administrador ativa o convite, entra pela "Minha empresa" e segue o "Pronto quando" acima pela tela.
4. Conferir na auditoria (`comum.Auditoria`) o nome de quem fez cada operação e, com o destino do CRM configurado, o `AcessoRevogado` da desativação.
