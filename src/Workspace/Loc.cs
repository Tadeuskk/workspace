using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using Microsoft.Win32;

namespace Workspace
{
    /// <summary>
    /// Idiomas de la interfaz. Cada texto se escribe en español en el código y ese mismo texto
    /// sirve de "clave" para buscar la traducción (ver Strings.cs). Si falta una traducción se muestra en español.
    /// </summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public static Loc I { get; } = new Loc();

        /// <summary>Idioma actual: "es" o "en".</summary>
        public static string Lang { get; private set; } = "es";

        /// <summary>Cambia cada vez que cambia el idioma (los textos de la interfaz se vuelven a calcular).</summary>
        public int Version { get; private set; }

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Se avisa después de cambiar el idioma (para rehacer textos calculados en código).</summary>
        public static event Action Changed;

        public static string T(string es)
        {
            if (string.IsNullOrEmpty(es) || Lang == "es") return es;
            return Strings.En.TryGetValue(es, out var en) ? en : es;
        }

        public static string F(string es, params object[] args) => string.Format(T(es), args);

        public static void SetLanguage(string lang)
        {
            lang = lang == "en" ? "en" : "es";
            if (lang == Lang && I.Version > 0) return;
            Lang = lang;
            I.Version++;
            I.PropertyChanged?.Invoke(I, new PropertyChangedEventArgs(nameof(Version)));
            Changed?.Invoke();
        }

        /// <summary>
        /// Idioma a usar: el elegido en Configuración; si no hay, el elegido en el instalador; si no, el de Windows
        /// (español si Windows está en español, inglés en cualquier otro caso).
        /// </summary>
        public static string Resolve(string setting)
        {
            if (setting == "es" || setting == "en") return setting;
            // El instalador guarda el idioma elegido. La clave lleva el nombre del autor para no chocar con otros
            // programas llamados "Workspace"; la clave vieja (sin autor) se sigue leyendo por las instalaciones anteriores.
            foreach (var path in new[] { @"Software\Tadeuskk\Workspace", @"Software\Workspace" })
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(path))
                    {
                        var v = (k?.GetValue("Language") as string ?? "").ToLowerInvariant();
                        if (v == "spanish" || v == "es") return "es";
                        if (v == "english" || v == "en") return "en";
                    }
                }
                catch (Exception e) { Log.Error("Loc.Resolve", e); }
            }
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";
        }
    }

    /// <summary>Traduce la clave (ConverterParameter) cada vez que cambia el idioma.</summary>
    public sealed class LocConverter : IValueConverter
    {
        public static readonly LocConverter Instance = new LocConverter();
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Loc.T(parameter as string ?? "");
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>En XAML: Text="{local:T 'Guardar cambios'}" muestra el texto en el idioma actual y se actualiza solo.</summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TExtension : MarkupExtension
    {
        public TExtension() { }
        public TExtension(string key) { Key = key; }

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var binding = new Binding(nameof(Loc.Version))
            {
                Source = Loc.I,
                Mode = BindingMode.OneWay,
                Converter = LocConverter.Instance,
                ConverterParameter = Key,
            };
            return binding.ProvideValue(serviceProvider);
        }
    }
}
