using System;
using System.IO;
using System.Linq;
using System.Text;
using Workspace;
using Xunit;

namespace Workspace.Tests
{
    /// <summary>
    /// Lo más importante de la app: nunca perder ni estropear workspaces.json.
    /// Cada prueba usa una carpeta temporal propia (nunca la real de %APPDATA%).
    /// </summary>
    public class StoreTests : IDisposable
    {
        readonly string root;
        readonly string dir;

        public StoreTests()
        {
            root = Path.Combine(Path.GetTempPath(), "ws-tests-" + Guid.NewGuid().ToString("N"));
            dir = Path.Combine(root, "Workspace");
            Directory.CreateDirectory(root);
            Store.UseDirectory(dir);
            Loc.SetLanguage("es");
        }

        public void Dispose()
        {
            Store.UseDirectory(null);
            try { Directory.Delete(root, true); } catch { }
        }

        // Archivo tal como lo escribía la versión 2.1 (System.Text.Json): debe seguir leyéndose igual.
        const string V21File = @"{
  ""version"": 3,
  ""settings"": {
    ""theme"": ""dark"",
    ""language"": ""en"",
    ""autostart"": true,
    ""closeToTray"": false,
    ""notifications"": true
  },
  ""profiles"": [
    {
      ""id"": ""a1b2c3d4"",
      ""name"": ""Estudio \""final\"""",
      ""icon"": ""📚"",
      ""color"": ""#7ee787"",
      ""shortcut"": ""Ctrl+Alt+2"",
      ""monitor"": ""\\\\.\\DISPLAY2"",
      ""timeout"": 20,
      ""lastActivated"": 1733000000000,
      ""kill"": [
        ""chrome.exe""
      ],
      ""items"": [
        {
          ""id"": ""i1"",
          ""enabled"": true,
          ""type"": ""app"",
          ""label"": ""VS Code"",
          ""path"": ""%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\Code.exe"",
          ""args"": ""{ultimo}"",
          ""layout"": ""left"",
          ""browser"": ""default"",
          ""remember"": true,
          ""exts"": ""py,js"",
          ""fallback"": """",
          ""lastFile"": ""C:\\código\\main.py""
        },
        {
          ""id"": ""i2"",
          ""enabled"": false,
          ""type"": ""url"",
          ""label"": """",
          ""path"": ""https://github.com"",
          ""args"": """",
          ""layout"": ""right"",
          ""browser"": ""chrome"",
          ""remember"": false,
          ""exts"": """",
          ""fallback"": """"
        }
      ]
    }
  ]
}";

        [Fact]
        public void LeeElFormatoDeLaVersion21()
        {
            var d = Store.FromJson(V21File);
            Assert.Equal("dark", d.Settings.Theme);
            Assert.Equal("en", d.Settings.Language);
            Assert.True(d.Settings.Autostart);
            Assert.False(d.Settings.CloseToTray);
            var p = Assert.Single(d.Profiles);
            Assert.Equal("Estudio \"final\"", p.Name);
            Assert.Equal("📚", p.Icon);
            Assert.Equal(@"\\.\DISPLAY2", p.Monitor);
            Assert.Equal(20, p.Timeout);
            Assert.Equal(1733000000000L, p.LastActivated);
            Assert.Equal(new[] { "chrome.exe" }, p.Kill);
            Assert.Equal(2, p.Items.Count);
            Assert.Equal(@"C:\código\main.py", p.Items[0].LastFile);
            Assert.True(p.Items[0].Remember);
            Assert.False(p.Items[1].Enabled);
            Assert.Null(p.Items[1].LastFile);
            Assert.Equal("chrome", p.Items[1].Browser);
        }

        [Fact]
        public void EscribirYLeerDaLoMismo()
        {
            var d = Store.FromJson(V21File);
            var text = Store.ToJson(d);
            Assert.Equal(text, Store.ToJson(Store.FromJson(text)));
            Assert.DoesNotContain("lastFile\": null", text); // los null no se escriben, como antes
        }

        [Fact]
        public void RecuperarPestanas_SeGuardaYSeLee_YSoloSeEscribeSiEstaActivado()
        {
            var d = Store.FromJson(V21File);
            Assert.False(d.Profiles[0].Items[1].RestoreTabs);
            Assert.DoesNotContain("restoreTabs", Store.ToJson(d)); // el archivo de quien no lo usa queda igual que antes

            d.Profiles[0].Items[1].RestoreTabs = true;
            var text = Store.ToJson(d);
            Assert.Contains("\"restoreTabs\": true", text);
            var again = Store.FromJson(text);
            Assert.True(again.Profiles[0].Items[1].RestoreTabs);
            Assert.False(again.Profiles[0].Items[0].RestoreTabs);
            Assert.Equal(text, Store.ToJson(again));
        }

        [Fact]
        public void EscribeConElMismoOrdenYSangriaQueLaVersion21()
        {
            // Mismo orden de campos, sangría y escapes que antes. Única diferencia: la 2.1 escribía los emoji
            // como 📚 y ahora van tal cual (más legible). Las dos formas se leen igual.
            // Desde la 2.3, el «{ultimo}» de VS Code se quita al leer (ver SeQuitaElUltimoDeVSCode).
            var normalized = V21File.Replace("\r\n", "\n").Replace(@"""args"": ""{ultimo}""", @"""args"": """"");
            Assert.Equal(normalized, Store.ToJson(Store.FromJson(V21File)).Replace("\r\n", "\n"));
        }

        [Theory]
        [InlineData(@"%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\Code.exe", "{ultimo}", "")]
        [InlineData("code", "--new-window {ultimo} --verbose", "--new-window --verbose")]
        [InlineData("code", "--verbose", "--verbose")]
        [InlineData("notepad.exe", "{ultimo}", "{ultimo}")] // las demás apps sí usan el último archivo: no se toca
        public void SeQuitaElUltimoDeVSCode(string path, string args, string expected)
        {
            var json = @"{ ""version"": 3, ""profiles"": [ { ""items"": [ { ""type"": ""app"", ""path"": """ + path + @""", ""args"": """ + args + @""" } ] } ] }";
            Assert.Equal(expected, Store.FromJson(json).Profiles[0].Items[0].Args);
        }

        [Fact]
        public void LeeEmojiEscapadosComoLosEscribiaLaVersion21()
        {
            var d = Store.FromJson(V21File.Replace("📚", "\\uD83D\\uDCDA"));
            Assert.Equal("📚", d.Profiles[0].Icon);
        }

        [Fact]
        public void ToleraComentariosComasSobrantesNumerosComoTextoYEntradasVacias()
        {
            var text = @"{
  // comentario
  ""version"": 3,
  ""profiles"": [
    null,
    { ""name"": ""A"", ""timeout"": ""25"", ""items"": [ null, { ""path"": ""notepad.exe"", ""campoNuevo"": 1, }, ], },
  ],
  /* otro */
}";
            var d = Store.FromJson(text);
            var p = Assert.Single(d.Profiles);
            Assert.Equal(25, p.Timeout);
            Assert.Equal("notepad.exe", Assert.Single(p.Items).Path);
            Assert.False(string.IsNullOrEmpty(p.Id)); // si faltaba, se crea uno
        }

        [Fact]
        public void SinArchivo_CreaElEjemplo()
        {
            var d = Store.Load(out var warning);
            Assert.Null(warning);
            Assert.Single(d.Profiles);
            Assert.True(File.Exists(Store.FilePath));
        }

        [Fact]
        public void ArchivoDanado_GuardaCopiaConFechaYAvisa()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Store.FilePath, "{ esto no es json");
            var d = Store.Load(out var warning);
            Assert.NotNull(warning);
            var copy = Assert.Single(Directory.GetFiles(dir, "workspaces.json.corrupto-*"));
            Assert.Equal("{ esto no es json", File.ReadAllText(copy));
            Assert.False(Store.ReadOnly);
            Assert.Single(d.Profiles);
        }

        [Fact]
        public void ArchivoEnUso_NoSeReemplazaPorElEjemplo()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Store.FilePath, V21File);
            AppData d;
            string warning;
            using (new FileStream(Store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // otro programa lo tiene bloqueado
            {
                d = Store.Load(out warning);
                Assert.True(Store.ReadOnly);
                Store.Save(d); // no debe escribir nada
            }
            Assert.NotNull(warning);
            Assert.Equal(V21File, File.ReadAllText(Store.FilePath));
            Assert.Empty(Directory.GetFiles(dir, "*.corrupto-*"));
        }

        [Fact]
        public void ArchivoDeUnaVersionMasNueva_NoSeSobrescribe()
        {
            Directory.CreateDirectory(dir);
            var newer = V21File.Replace("\"version\": 3", "\"version\": 4");
            File.WriteAllText(Store.FilePath, newer);
            var d = Store.Load(out var warning);
            Assert.NotNull(warning);
            Assert.True(Store.ReadOnly);
            Assert.Single(d.Profiles);
            Store.Save(d);
            Assert.Equal(newer, File.ReadAllText(Store.FilePath));
        }

        [Fact]
        public void Guardar_DejaCopiaDeLaVersionAnterior()
        {
            var d = Store.Load(out _);
            d.Profiles[0].Name = "Primero";
            Store.Save(d);
            d.Profiles[0].Name = "Segundo";
            Store.Save(d);
            Assert.Contains("Segundo", File.ReadAllText(Store.FilePath, Encoding.UTF8));
            Assert.Contains("Primero", File.ReadAllText(Store.BackupPath, Encoding.UTF8));
            Assert.False(File.Exists(Store.FilePath + ".tmp"));
        }

        [Fact]
        public void CarpetaAnterior_SeMueveSiNoHayNueva()
        {
            var old = Path.Combine(root, "Workspace Launcher");
            Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "workspaces.json"), V21File);
            var d = Store.Load(out var warning);
            Assert.Null(warning);
            Assert.False(Directory.Exists(old));
            Assert.Equal("a1b2c3d4", d.Profiles.Single().Id);
        }

        [Fact]
        public void CarpetaAnteriorDistinta_NoSeBorraNada()
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Store.FilePath, V21File.Replace("Estudio", "Nuevo"));
            var old = Path.Combine(root, "Workspace Launcher");
            Directory.CreateDirectory(Path.Combine(old, "sub"));
            File.WriteAllText(Path.Combine(old, "workspaces.json"), V21File);
            File.WriteAllText(Path.Combine(old, "sub", "otro.txt"), "x");

            var d = Store.Load(out var warning);

            Assert.NotNull(warning);                                          // se avisa
            Assert.StartsWith("Nuevo", d.Profiles.Single().Name);             // se usan los actuales
            var kept = Assert.Single(Directory.GetDirectories(dir, "version-anterior-*"));
            Assert.Equal(V21File, File.ReadAllText(Path.Combine(kept, "workspaces.json"))); // y los viejos siguen ahí
            Assert.True(File.Exists(Path.Combine(kept, "sub", "otro.txt")));
        }

        [Fact]
        public void Clonar_NoCompartelosElementos()
        {
            var p = Store.FromJson(V21File).Profiles[0];
            var c = Store.Clone(p);
            Assert.Equal(Store.Serialize(p), Store.Serialize(c));
            c.Items[0].Path = "otro.exe";
            Assert.NotEqual("otro.exe", p.Items[0].Path);
        }
    }
}
