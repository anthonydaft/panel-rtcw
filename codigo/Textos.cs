// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace PanelCoop;

/// <summary>Un texto del XAML que cambia solo con el idioma: Content="{p:Textos 'Iniciar servidor'}".</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class Textos(string clave) : MarkupExtension
{
    sealed class Senal : INotifyPropertyChanged { public event PropertyChangedEventHandler? PropertyChanged; public string Idioma => PanelCoop.Idioma.Actual; public void Avisar() => PropertyChanged?.Invoke(this, new(nameof(Idioma))); }
    sealed class Traduce : IValueConverter
    {
        public object Convert(object v, Type t, object clave, CultureInfo c) => Tr((string)clave);
        public object ConvertBack(object v, Type t, object clave, CultureInfo c) => throw new NotSupportedException();
    }
    static readonly Senal senal = new(); static readonly Traduce traduce = new();
    public static void Avisar() => senal.Avisar();
    public override object ProvideValue(IServiceProvider s) => new Binding(nameof(Senal.Idioma)) { Source = senal, Converter = traduce, ConverterParameter = clave, Mode = BindingMode.OneWay }.ProvideValue(s);
}
