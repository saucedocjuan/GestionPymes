using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

public class PaginacionTests
{
    [Fact]
    public void La_paginacion_devuelve_solo_la_pagina_y_el_total_real()
    {
        using var esc = new Escenario();
        for (int i = 0; i < 250; i++)
            esc.UoW.Productos.Agregar(new Producto { Codigo = $"P-{i:000}", Nombre = "Producto " + i });

        var pagina = esc.UoW.Productos.ListarPaginado(3, 100);

        Assert.Equal(250, pagina.Total);
        Assert.Equal(3, pagina.TotalPaginas);
        Assert.Equal(50, pagina.Items.Count);
        Assert.Equal("P-200", pagina.Items[0].Codigo);
    }

    [Fact]
    public void La_paginacion_respeta_la_empresa_activa()
    {
        using var esc = new Escenario();
        esc.UoW.Productos.Agregar(new Producto { Codigo = "UNE", Nombre = "Empresa 1" });
        Assert.True(esc.Empresas.Crear("Otra empresa"));
        var empresa = esc.Empresas.ListarActivas().Single(e => e.Nombre == "Otra empresa");
        Assert.True(esc.Empresas.Seleccionar(empresa.Id));
        esc.UoW.Productos.Agregar(new Producto { Codigo = "DOS", Nombre = "Empresa 2" });

        var pagina = esc.UoW.Productos.ListarPaginado(1, 10);

        Assert.Equal(1, pagina.Total);
        Assert.Equal("DOS", Assert.Single(pagina.Items).Codigo);

        ContextoEmpresa.Id = ContextoEmpresa.Principal;
        Assert.Equal("UNE", Assert.Single(esc.UoW.Productos.ListarPaginado(1, 10).Items).Codigo);
    }

    [Fact]
    public void Prueba_de_carga_con_100000_productos()
    {
        using var esc = new Escenario();
        for (int i = 0; i < 100_000; i++)
            esc.UoW.Productos.Agregar(new Producto { Codigo = $"LOAD-{i}", Nombre = "Producto " + i });

        var pagina = esc.UoW.Productos.ListarPaginado(1000, 100);

        Assert.Equal(100_000, pagina.Total);
        Assert.Equal(100, pagina.Items.Count);
        Assert.Equal("LOAD-99900", pagina.Items[0].Codigo);
    }
}
