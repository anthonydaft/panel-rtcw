// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;

namespace PanelCoop;

/// <summary>Lo que el núcleo necesita del sistema operativo. Cada sistema trae la suya y se elige al arrancar.</summary>
public interface IPlataforma
{
    /// <summary>Crea un segundo nombre para un archivo sin copiarlo. false si no se puede: por ejemplo, está en otro disco.</summary>
    bool EnlaceDuro(string nuevo, string existente);
    /// <summary>La ruta sin acentos que ofrezca el sistema; vacía si no la hay.</summary>
    string RutaCorta(string ruta);
    /// <summary>Orden de nombres como en el explorador de archivos: 2 antes que 10.</summary>
    int Comparar(string a, string b);
    /// <summary>Cifra o descifra para este usuario en este equipo. null si no se puede.</summary>
    byte[]? Proteger(byte[] datos, bool cifrar);

    /// <summary>Carpetas de las tiendas de juegos; dentro, cada juego está en "steamapps/common".</summary>
    IEnumerable<string> Bibliotecas();
    /// <summary>Juegos instalados por otras tiendas, cada uno con su carpeta.</summary>
    IEnumerable<string> Instalados();
    IEnumerable<string> CarpetasDeProgramas();

    /// <summary>Procesos que deben cerrarse si el panel se cierra de golpe.</summary>
    IGrupo NuevoGrupo();
    /// <summary>Escribe una orden en la consola de un proceso y espera a que la lea. Falla con Win32Exception.</summary>
    void EscribirEnConsola(Process p, string orden);
    /// <summary>Enseña u oculta esa consola.</summary>
    void AlternarConsola(Process p);
    /// <summary>Esconde las ventanas de un proceso.</summary>
    void Ocultar(int pid);
    /// <summary>Pulsa una tecla en las ventanas de un proceso, sin traerlas al frente.</summary>
    Task Pulsar(int pid, int tecla, int codigo);
}

public interface IGrupo : IDisposable { void Agregar(Process p); }

public static class Plataforma
{
    static IPlataforma? actual;
    /// <summary>La del sistema donde corre el panel. La pone el programa, antes de nada.</summary>
    public static IPlataforma Actual { get => actual ?? throw new InvalidOperationException("Falta elegir la plataforma al arrancar."); set => actual = value; }
}
