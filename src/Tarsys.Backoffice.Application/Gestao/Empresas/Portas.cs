using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.Application.Gestao.Empresas;

/// <summary>Escrita do agregado Empresa (porta; implementação na Infrastructure).</summary>
public interface IEmpresaRepositorio
{
    /// <summary>O código já vem normalizado (maiúsculas).</summary>
    Task<bool> CodigoExisteAsync(string codigo, CancellationToken ct);

    /// <summary>Carrega a empresa com as unidades, rastreada para alteração.</summary>
    Task<Empresa?> ObterAsync(Guid id, CancellationToken ct);

    void Adicionar(Empresa empresa);

    /// <summary>Confere a versão lida pelo cliente (concorrência otimista, research R4).</summary>
    void DefinirVersaoEsperada(Empresa empresa, uint versao);
}
