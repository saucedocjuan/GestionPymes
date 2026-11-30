using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;

namespace GestionPymes.Tests;

public class BackupProgramadoTests
{
    private sealed class RespaldadorFalso(string destino) : IRespaldador
    {
        public string Crear(string? archivo = null, int timeoutSegundos = 120)
        {
            archivo ??= Path.Combine(destino, "gestionpymes-falso.dump");
            Directory.CreateDirectory(Path.GetDirectoryName(archivo)!);
            File.WriteAllText(archivo, "PGDMP falso de prueba");
            return archivo;
        }

        public void Verificar(string archivo)
        {
            if (!File.Exists(archivo)) throw new InvalidOperationException("No existe el dump.");
        }

        public void Restaurar(string archivo, int timeoutSegundos = 600) { }
    }

    [Fact]
    public void El_respaldo_programado_respeta_frecuencia_y_activacion()
    {
        using var esc = new Escenario();
        string destino = Path.Combine(Path.GetTempPath(), "gp-backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(esc.Backup.Configurar(true, 2, destino, 3));
            Assert.True(esc.Backup.DebeEjecutarAhora(esc.Reloj.Ahora));

            var resultado = esc.Backup.Ejecutar(new RespaldadorFalso(destino));
            Assert.True(resultado);
            Assert.False(esc.Backup.DebeEjecutarAhora(esc.Reloj.Ahora));
            Assert.True(esc.Backup.DebeEjecutarAhora(esc.Reloj.Ahora.AddHours(2)));

            Assert.True(esc.Backup.Configurar(false, 2, destino, 3));
            Assert.False(esc.Backup.DebeEjecutarAhora(esc.Reloj.Ahora.AddHours(5)));
        }
        finally
        {
            try { Directory.Delete(destino, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void El_respaldo_actualiza_el_estado_y_deja_constancia_en_auditoria()
    {
        using var esc = new Escenario();
        string destino = Path.Combine(Path.GetTempPath(), "gp-backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(esc.Backup.Configurar(true, 24, destino, 2));
            Assert.True(esc.Backup.Ejecutar(new RespaldadorFalso(destino)));

            var config = esc.UoW.ConfiguracionesBackup.Listar().Single();
            Assert.Equal(esc.Reloj.Ahora, config.UltimoBackup);
            Assert.StartsWith("OK", config.UltimoResultado);
            Assert.Contains(esc.Auditoria.Listar(), a => a.Entidad == "Backup");
        }
        finally
        {
            try { Directory.Delete(destino, true); } catch (IOException) { }
        }
    }
}
