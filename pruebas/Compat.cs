// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

/// <summary>Nombres cortos para las pruebas, que sí hablan de juegos concretos.</summary>
static class Compat
{
    extension(Edicion e)
    {
        public bool EsMp => e == Juegos.Mp;
        public bool EsEt => e == Juegos.Et;
        public static Edicion Coop => Juegos.Coop;
        public static Edicion Mp => Juegos.Mp;
        public static Edicion Et => Juegos.Et;
    }
    extension(Edicion e)
    {
        public string Modo(string mapa, string pedido) => ((JuegoPorRcon)e).Modo(mapa, pedido);
        public string Siguiente(Perfil p, string mapa) => ((JuegoPorRcon)e).Siguiente(p, mapa);
    }
    extension(Datos d)
    {
        public Dictionary<string, string> Juego { get => d.AjustesDe(Juegos.Coop); set => d.Tabla(Juegos.Coop.ClaveAjustes, value); }
        public Dictionary<string, string> JuegoMp { get => d.AjustesDe(Juegos.Mp); set => d.Tabla(Juegos.Mp.ClaveAjustes, value); }
        public Dictionary<string, string> JuegoEt { get => d.AjustesDe(Juegos.Et); set => d.Tabla(Juegos.Et.ClaveAjustes, value); }
        public Dictionary<string, string> TeclasJuego { get => d.TeclasDe(Juegos.Coop); set => d.Tabla(Juegos.Coop.ClaveTeclas, value); }
        public Dictionary<string, string> TeclasMp { get => d.TeclasDe(Juegos.Mp); set => d.Tabla(Juegos.Mp.ClaveTeclas, value); }
        public Dictionary<string, string> TeclasEt { get => d.TeclasDe(Juegos.Et); set => d.Tabla(Juegos.Et.ClaveTeclas, value); }
    }
}
