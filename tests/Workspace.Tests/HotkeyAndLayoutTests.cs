using System.Linq;
using System.Windows.Input;
using Workspace;
using Xunit;

namespace Workspace.Tests
{
    public class HotkeyTests
    {
        [Theory]
        [InlineData("Ctrl+Alt+1", 2u | 1u, (uint)'1')]
        [InlineData("ctrl + shift + a", 2u | 4u, (uint)'A')]
        [InlineData("Super+F13", 8u, 0x7Cu)]
        [InlineData("Ctrl+num5", 2u, 0x65u)]
        [InlineData("CmdOrCtrl+Up", 2u, 0x26u)]   // formato de la versión 1 (Electron)
        [InlineData("Alt+Enter", 1u, 0x0Du)]
        public void EntiendeAtajosValidos(string text, uint mods, uint vk)
        {
            Assert.True(HotkeyManager.TryParse(text, out var m, out var v));
            Assert.Equal(mods, m);
            Assert.Equal(vk, v);
        }

        [Theory]
        [InlineData("")]
        [InlineData("A")]            // sin modificador
        [InlineData("Ctrl+Alt")]     // sin tecla
        [InlineData("Ctrl+A+B")]     // dos teclas
        [InlineData("Ctrl++")]
        [InlineData("Ctrl+F25")]
        [InlineData("Ctrl+Ñ")]
        public void RechazaAtajosInvalidos(string text) => Assert.False(HotkeyManager.TryParse(text, out _, out _));

        [Fact]
        public void LoQueSeGrabaEnElEditorSeVuelveALeer()
        {
            var keys = new[] { Key.A, Key.D7, Key.NumPad3, Key.F5, Key.Space, Key.OemMinus, Key.Home };
            foreach (var k in keys)
            {
                var text = HotkeyManager.FromKey(k, ModifierKeys.Control | ModifierKeys.Alt);
                Assert.NotNull(text);
                Assert.True(HotkeyManager.TryParse(text, out _, out _), text);
            }
            Assert.Null(HotkeyManager.FromKey(Key.A, ModifierKeys.None)); // exige un modificador
        }
    }

    public class LayoutTests
    {
        static Win32.RECT R(int l, int t, int r, int b) => new Win32.RECT { Left = l, Top = t, Right = r, Bottom = b };

        [Fact]
        public void LasMitadesCubrenTodoSinHuecosConAnchoImpar()
        {
            var work = R(0, 0, 1921, 1041);
            var left = Catalog.RectFor(Catalog.Layout("left"), work);
            var right = Catalog.RectFor(Catalog.Layout("right"), work);
            Assert.Equal(0, left.Left);
            Assert.Equal(left.Right, right.Left);
            Assert.Equal(1921, right.Right);
            Assert.Equal(1041, left.Bottom);
        }

        [Fact]
        public void RespetaMonitoresConCoordenadasNegativas()
        {
            var work = R(-1920, 0, 0, 1040); // monitor a la izquierda del principal
            var br = Catalog.RectFor(Catalog.Layout("br"), work);
            Assert.Equal(-960, br.Left);
            Assert.Equal(520, br.Top);
            Assert.Equal(0, br.Right);
            Assert.Equal(1040, br.Bottom);
            var max = Catalog.RectFor(Catalog.Layout("max"), work);
            Assert.Equal(work.Left, max.Left);
            Assert.Equal(work.Right, max.Right);
        }

        [Fact]
        public void PosicionDesconocida_NoMueve() => Assert.False(Catalog.Layout("algo-raro").Move);

        [Fact]
        public void ExtensionesSeNormalizan() =>
            Assert.Equal(new[] { "docx", "pdf", "txt" }, Catalog.ParseExts(".PDF, docx;txt  pdf").OrderBy(x => x).ToArray());

        [Fact]
        public void MonitorGuardadoSinConectar_UsaElPrincipalSinPerderLaEleccion()
        {
            var all = new System.Collections.Generic.List<MonitorInfo>
            {
                new MonitorInfo { Id = "A", GdiName = @"\\.\DISPLAY1", Primary = true },
                new MonitorInfo { Id = "B", GdiName = @"\\.\DISPLAY2" },
            };
            Assert.Equal("A", Win32.PickMonitor("no-conectado", all).Id);
            Assert.Equal("B", Win32.PickMonitor("B", all).Id);
            Assert.Equal("B", Win32.PickMonitor(@"\\.\DISPLAY2", all).Id); // configuraciones viejas
        }
    }
}
