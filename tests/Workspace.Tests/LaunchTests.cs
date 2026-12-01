using System;
using System.Collections.Generic;
using System.IO;
using Workspace;
using Xunit;

namespace Workspace.Tests
{
    /// <summary>Reglas de seguridad y armado de comandos al abrir elementos.</summary>
    public class LaunchTests
    {
        public LaunchTests() { Loc.SetLanguage("es"); }

        [Theory]
        [InlineData("steam://rungameid/252950", true)]
        [InlineData("spotify:", true)]
        [InlineData("com.epicgames.launcher://apps", true)]
        [InlineData("file:///C:/Windows/System32/calc.exe", false)]
        [InlineData("FILE:///C:/x.exe", false)]
        [InlineData("ms-msdt:/id PCWDiagnostic", false)]
        [InlineData("search-ms:query=x", false)]
        [InlineData("C:\\Windows\\notepad.exe", false)]
        [InlineData("\\\\servidor\\carpeta", false)]
        [InlineData("sin-esquema", false)]
        public void ValidaURIs(string uri, bool ok) => Assert.Equal(ok, Launch.Validate(ItemTypes.Uri, uri).Ok);

        [Theory]
        [InlineData("https://github.com", true)]
        [InlineData("github.com", true)]
        [InlineData("ftp://servidor", false)]
        [InlineData("javascript:alert(1)", false)]
        public void ValidaURLs(string url, bool ok) => Assert.Equal(ok, Launch.Validate(ItemTypes.Url, url).Ok);

        [Fact]
        public void ElMotorNoAbreURIsBloqueadasAunqueVenganDeUnArchivoEditado()
        {
            var it = new WorkspaceItem { Type = ItemTypes.Uri, Path = "file:///C:/Windows/System32/calc.exe" };
            Assert.Throws<LaunchException>(() => Launch.Start(it));
        }

        [Fact]
        public void ListaDeCierre_QuitaProcesosDeWindowsYNombresRaros()
        {
            var refused = new List<string>();
            var kill = Launch.NormalizeKill(new[] { "chrome", " chrome.exe ", "explorer.exe", "CSRSS.EXE", "carpeta/malo.exe", "", null, "Discord.exe" }, refused);
            Assert.Equal(new[] { "chrome.exe", "Discord.exe" }, kill);
            Assert.Equal(new[] { "explorer.exe", "CSRSS.EXE" }, refused);
        }

        [Fact]
        public void Argumentos_SeExpandenAntesDeAgregarElArchivo()
        {
            // Un archivo recordado con "%" en el nombre no debe tomarse como variable de entorno.
            var dir = Path.Combine(Path.GetTempPath(), "ws-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var file = Path.Combine(dir, "100%TEMP%.txt");
                File.WriteAllText(file, "");
                var it = new WorkspaceItem { Type = ItemTypes.App, Path = "notepad.exe", Args = "--x {ultimo}", Remember = true, LastFile = file };
                var (args, used) = Launch.ResolveArgs(it);
                Assert.Equal(file, used);
                Assert.Equal("--x \"" + file + "\"", args);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void Argumentos_SinMarcador_ElArchivoVaAlFinal()
        {
            var file = Path.GetTempFileName();
            try
            {
                var it = new WorkspaceItem { Type = ItemTypes.App, Path = "x.exe", Args = "", Remember = true, LastFile = file };
                Assert.Equal("\"" + file + "\"", Launch.ResolveArgs(it).Args);
            }
            finally { File.Delete(file); }
        }

        [Theory]
        [InlineData("C:\\", "C:\\")]
        [InlineData("C:", "C:\\")]
        [InlineData("C:\\Mis cosas\\", "\"C:\\Mis cosas\"")]
        [InlineData("D:\\a", "\"D:\\a\"")]
        public void CarpetaParaElExplorador_SinBarraFinalDentroDeComillas(string path, string expected) =>
            Assert.Equal(expected, Launch.FolderArg(path));

        [Fact]
        public void MensajesDeError_EnEspanolYSinTextoTecnico()
        {
            Assert.Equal(Loc.T("El archivo está en uso o no se pudo leer. Prueba de nuevo en unos segundos."), Launch.Friendly(new IOException("x")));
            Assert.Equal(Loc.T("No hay permiso para usar ese archivo o carpeta."), Launch.Friendly(new UnauthorizedAccessException("x")));
            Assert.Equal(Loc.T("Permiso denegado al abrir el programa."), Launch.Friendly(new System.ComponentModel.Win32Exception(5)));
        }
    }
}
