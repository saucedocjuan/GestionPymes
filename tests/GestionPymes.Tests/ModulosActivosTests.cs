using GestionPymes.Application.Authorization;
using GestionPymes.Domain;

namespace GestionPymes.Tests;

public class ModulosActivosTests
{
    [Fact]
    public void Modulo_desactivado_no_es_permitido_ni_siquiera_para_administrador()
    {
        try
        {
            using var esc = new Escenario();
            Assert.True(Permisos.Puede(Rol.Administrador, Modulo.Compras, Accion.Leer));

            Permisos.ConfigurarModulosActivos(string.Join(",", Enum.GetValues<Modulo>()
                .Where(m => m != Modulo.Compras)));

            Assert.False(Permisos.ModuloActivo(Modulo.Compras));
            Assert.False(Permisos.Puede(Rol.Administrador, Modulo.Compras, Accion.Leer));
            Assert.Empty(esc.Compras.Listar());

            // El núcleo nunca se puede desactivar, aunque se omita de la cadena.
            Assert.True(Permisos.ModuloActivo(Modulo.Configuracion));
            Assert.True(Permisos.ModuloActivo(Modulo.Auditoria));
            Assert.True(Permisos.ModuloActivo(Modulo.Inicio));
        }
        finally { Permisos.ConfigurarModulosActivos(null); }
    }

    [Fact]
    public void Guardar_configuracion_aplica_la_activacion_y_cadena_vacia_reactiva_todo()
    {
        try
        {
            using var esc = new Escenario();
            var config = esc.Configuracion.Obtener();
            config.ModulosActivos = string.Join(",", Enum.GetValues<Modulo>()
                .Where(m => m != Modulo.Tesoreria));
            Assert.True(esc.Configuracion.Guardar(config));
            Assert.False(Permisos.ModuloActivo(Modulo.Tesoreria));
            Assert.Empty(esc.Tesoreria.Cajas());

            config = esc.Configuracion.Obtener();
            config.ModulosActivos = string.Empty;
            Assert.True(esc.Configuracion.Guardar(config));
            Assert.True(Permisos.ModuloActivo(Modulo.Tesoreria));
        }
        finally { Permisos.ConfigurarModulosActivos(null); }
    }

    [Fact]
    public void Los_menus_que_compartian_permiso_tienen_activacion_independiente()
    {
        Assert.True(Permisos.EsModuloOpcional(Modulo.Electronica));
        Assert.True(Permisos.EsModuloOpcional(Modulo.ReportesAvanzados));
        Assert.Equal("Fact. electrónica", Permisos.EtiquetaModulo(Modulo.Electronica));
        Assert.Equal("Facturación", Permisos.EtiquetaModulo(Modulo.Facturacion));
    }
}
