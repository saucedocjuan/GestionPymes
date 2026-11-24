using GestionPymes.Infrastructure.Persistencia;

namespace GestionPymes.Tests;

/// <summary>Regresiones del Sprint 3 (operabilidad) del plan de remediación.</summary>
public class OperabilidadP1Tests
{
    [Fact]
    public void Un_snapshot_json_corrupto_no_impide_arrancar_y_deja_copia()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "gp-corrupto-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(archivo, "{ this is not json");
            var uow = new UnidadDeTrabajoMemoria(archivo);

            Assert.NotNull(uow.ErrorCarga);
            Assert.Contains("copia", uow.ErrorCarga, StringComparison.OrdinalIgnoreCase);
            Assert.Single(uow.Usuarios.Listar()); // seed del administrador
            Assert.Contains(Directory.GetFiles(Path.GetDirectoryName(archivo)!, "*.bak-*"), b => b.StartsWith(archivo));
        }
        finally
        {
            foreach (string ruta in Directory.GetFiles(Path.GetDirectoryName(archivo)!, Path.GetFileName(archivo) + "*"))
                File.Delete(ruta);
        }
    }

    [Fact]
    public void Una_version_de_snapshot_desconocida_se_trata_como_corrupta()
    {
        string archivo = Path.Combine(Path.GetTempPath(), "gp-version-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(archivo, "{\"Version\":99,\"Clientes\":[]}");
            var uow = new UnidadDeTrabajoMemoria(archivo);
            Assert.NotNull(uow.ErrorCarga);
            Assert.Contains("versión", uow.ErrorCarga, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(uow.Clientes.Listar());
        }
        finally
        {
            foreach (string ruta in Directory.GetFiles(Path.GetDirectoryName(archivo)!, Path.GetFileName(archivo) + "*"))
                File.Delete(ruta);
        }
    }
}
