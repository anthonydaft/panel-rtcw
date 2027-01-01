// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Direcciones de este PC, para decirlas a los amigos y para la descarga rápida.</summary>
public static class Red
{
    public static IEnumerable<(string Ip, string Red)> Direcciones() =>
        from n in NetworkInterface.GetAllNetworkInterfaces()
        where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
        // Primero la conexión que sale a internet; al final, las redes de máquinas virtuales.
        orderby Regex.IsMatch(n.Name + n.Description, "VMware|VirtualBox|Hyper-V|vEthernet|WSL", RegexOptions.IgnoreCase), n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0") descending
        from a in n.GetIPProperties().UnicastAddresses
        where a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254")
        select (a.Address.ToString(), n.Name);

    /// <summary>La dirección pública del perfil, sin su puerto.</summary>
    public static string Publica(Perfil p) => Regex.Match(p.DireccionPublica.Trim(), @"^(?:\w+://)?([\w.-]+)").Groups[1].Value;
    /// <summary>La que se eligió para la descarga rápida; si ya no existe, la pública o la primera de este PC.</summary>
    public static string Anfitrion(Perfil p) => p.DireccionWeb != "" && (p.DireccionWeb == Publica(p) || Direcciones().Any(d => d.Ip == p.DireccionWeb)) ? p.DireccionWeb
        : Publica(p) is { Length: > 0 } s ? s : Direcciones().Select(d => d.Ip).FirstOrDefault() ?? "127.0.0.1";
}
