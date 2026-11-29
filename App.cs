using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Draw = System.Drawing;

namespace AntiDuploClique {
    static class Programa {
        [STAThread]
        static int Main(string[] args) {
            if (args.Contains("--teste")) return Teste.Rodar();
            bool novo; var mutex = new Mutex(true, "AntiDuploClique.Instancia", out novo);
            var sinal = new EventWaitHandle(false, EventResetMode.AutoReset, "AntiDuploClique.Mostrar");
            if (!novo) { sinal.Set(); return 0; } // already running: ask it to show the panel
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Erro(e.ExceptionObject);
            var filtro = new Filtro(); Config.Carregar(filtro);
            try { if (Inicializacao.Ativa) Inicializacao.Ativa = true; } catch (Exception e) { Log.Erro(e); } // repairs entries from older versions and a moved exe
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log.Erro(e.Exception); e.Handled = true; };
            var bandeja = new Bandeja(app, filtro, !args.Contains("--bandeja"));
            Gancho.Iniciar(filtro, b => app.Dispatcher.BeginInvoke(new Action(bandeja.Atualizar)));
            var ouvinte = new Thread(() => { while (sinal.WaitOne()) app.Dispatcher.BeginInvoke(new Action(bandeja.MostrarPainel)); });
            ouvinte.IsBackground = true; ouvinte.Start();
            app.Run();
            bandeja.Dispose(); GC.KeepAlive(mutex);
            return 0;
        }
    }

    static class Cores {
        public static Color Hex(string h) { return (Color)ColorConverter.ConvertFromString(h); }
        public static SolidColorBrush B(string h) { var b = new SolidColorBrush(Hex(h)); b.Freeze(); return b; }
    }

    class Bandeja : IDisposable {
        readonly Application app;
        readonly Filtro filtro;
        readonly Forms.NotifyIcon icone = new Forms.NotifyIcon();
        readonly Painel painel;
        readonly Forms.ToolStripMenuItem pausar;
        Draw.Icon iconeAtual;

        public Bandeja(Application app, Filtro filtro, bool abrirPainel) {
            this.app = app; this.filtro = filtro;
            painel = new Painel(filtro, Sair, Atualizar);
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir painel", null, delegate { MostrarPainel(); });
            pausar = new Forms.ToolStripMenuItem("Pausar", null, delegate { filtro.Ligado = !filtro.Ligado; Config.Salvar(filtro); Atualizar(); });
            menu.Items.Add(pausar);
            menu.Items.Add("Sair", null, delegate { Sair(); });
            icone.ContextMenuStrip = menu;
            icone.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) { if (painel.IsVisible) painel.Hide(); else MostrarPainel(); } };
            icone.Visible = true;
            Atualizar();
            if (abrirPainel) app.Dispatcher.BeginInvoke(new Action(MostrarPainel));
        }

        public void MostrarPainel() { painel.Atualizar(); painel.Posicionar(); painel.Show(); painel.Activate(); }

        public void Atualizar() {
            painel.Atualizar();
            pausar.Text = filtro.Ligado ? "Pausar" : "Ativar";
            var dica = "Anti duplo clique: " + (filtro.Ligado ? "ligado · " + filtro.Bloqueados.Sum() + " bloqueados" : "pausado");
            icone.Text = dica.Length > 63 ? dica.Substring(0, 63) : dica;
            var novo = DesenharIcone(filtro.Ligado);
            icone.Icon = novo;
            if (iconeAtual != null) { DestroyIcon(iconeAtual.Handle); iconeAtual.Dispose(); }
            iconeAtual = novo;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        // Mouse outline with a single click dot: green when protecting, grey when paused.
        public static Draw.Icon DesenharIcone(bool ligado) {
            var c = ligado ? Draw.Color.FromArgb(52, 211, 153) : Draw.Color.FromArgb(124, 133, 148);
            using (var bmp = new Draw.Bitmap(32, 32))
            using (var g = Draw.Graphics.FromImage(bmp))
            using (var caneta = new Draw.Pen(c, 3f))
            using (var tinta = new Draw.SolidBrush(c)) {
                g.SmoothingMode = Draw.Drawing2D.SmoothingMode.AntiAlias;
                using (var p = Arredondado(new Draw.RectangleF(7, 2, 18, 28), 9)) g.DrawPath(caneta, p);
                g.DrawLine(caneta, 16, 3, 16, 12);
                g.FillEllipse(tinta, 18.5f, 5.5f, 5, 5);
                return Draw.Icon.FromHandle(bmp.GetHicon());
            }
        }

        static Draw.Drawing2D.GraphicsPath Arredondado(Draw.RectangleF r, float raio) {
            var p = new Draw.Drawing2D.GraphicsPath(); float d = raio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        void Sair() { icone.Visible = false; app.Shutdown(); }
        public void Dispose() { icone.Visible = false; icone.Dispose(); }
    }

    class Painel : Window {
        readonly Filtro filtro;
        readonly TextBlock subtitulo = new TextBlock(), contador = new TextBlock(), estado = new TextBlock(), detalhe = new TextBlock(), testeTexto = new TextBlock();
        readonly Border estadoPilula, destaque;
        int cliquesTeste;
        static readonly FontFamily Fonte = new FontFamily("Segoe UI Variable Display, Segoe UI");
        static readonly FontFamily Icones = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly int[] Conjuntos = { 1, 3, 31 }; // left / left+right / all, as button bit masks
        static readonly string[] NomesConjuntos = { "Esquerdo", "Esquerdo e direito", "Todos" };

        public Painel(Filtro filtro, Action sair, Action aoMudar) {
            this.filtro = filtro;
            Title = "Anti Duplo Clique"; Width = 384; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; FontFamily = Fonte;
            Deactivated += delegate { Hide(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
            Closing += (s, e) => { e.Cancel = true; Hide(); };

            var raiz = new Border {
                Margin = new Thickness(14), CornerRadius = new CornerRadius(18), Padding = new Thickness(18),
                BorderBrush = Cores.B("#2C313C"), BorderThickness = new Thickness(1),
                Background = new LinearGradientBrush(Cores.Hex("#1C1F27"), Cores.Hex("#14161C"), 90),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black }
            };
            var corpo = new StackPanel(); raiz.Child = corpo;

            var topo = new Grid { Margin = new Thickness(2, 0, 0, 14) };
            topo.ColumnDefinitions.Add(new ColumnDefinition());
            topo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titulos = new StackPanel();
            titulos.Children.Add(new TextBlock { Text = "Anti duplo clique", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            subtitulo.FontSize = 12; subtitulo.Foreground = Cores.B("#8B93A1"); subtitulo.Margin = new Thickness(0, 2, 0, 0);
            titulos.Children.Add(subtitulo);
            topo.Children.Add(titulos);
            var fechar = BotaoIcone("", "Fechar painel", delegate { Hide(); });
            fechar.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(fechar, 1); topo.Children.Add(fechar);
            corpo.Children.Add(topo);

            // Status card: big counter plus the on/off pill.
            destaque = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 14, 16, 16), Margin = new Thickness(0, 0, 0, 10),
                Background = Cores.B("#20242D"), BorderBrush = Cores.B("#2A2F3A"), BorderThickness = new Thickness(1) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            contador.FontSize = 34; contador.FontWeight = FontWeights.SemiBold;
            textos.Children.Add(contador);
            detalhe.FontSize = 12; detalhe.Foreground = Cores.B("#8B93A1"); detalhe.TextWrapping = TextWrapping.Wrap;
            textos.Children.Add(detalhe);
            g.Children.Add(textos);
            estado.FontSize = 12.5; estado.FontWeight = FontWeights.SemiBold;
            estadoPilula = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6, 14, 6), Child = estado };
            var alternar = BotaoBase(estadoPilula, delegate { filtro.Ligado = !filtro.Ligado; Config.Salvar(filtro); aoMudar(); });
            alternar.Padding = new Thickness(0); alternar.VerticalAlignment = VerticalAlignment.Center; alternar.ToolTip = "Ligar ou pausar a proteção";
            AutomationProperties.SetName(alternar, "Ligar ou pausar a proteção");
            Grid.SetColumn(alternar, 1); g.Children.Add(alternar);
            destaque.Child = g;
            corpo.Children.Add(destaque);

            corpo.Children.Add(new TextBlock { Text = "AJUSTES", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Cores.B("#6B7383"), Margin = new Thickness(2, 4, 0, 6) });
            corpo.Children.Add(Ajuste("Botões protegidos", () => NomesConjuntos[Math.Max(0, Array.IndexOf(Conjuntos, Mascara()))], () => {
                int i = Array.IndexOf(Conjuntos, Mascara()); int m = Conjuntos[(i + 1) % Conjuntos.Length];
                for (int b = 0; b < Filtro.Botoes; b++) filtro.Protegido[b] = (m >> b & 1) == 1;
            }, aoMudar));
            corpo.Children.Add(Ajuste("Ignorar cliques repetidos em menos de", () => filtro.Limite + " ms", () => {
                filtro.Limite = Config.Limites[(Array.IndexOf(Config.Limites, filtro.Limite) + 1) % Config.Limites.Length];
            }, aoMudar));
            corpo.Children.Add(new TextBlock { Text = "Seu duplo clique de verdade leva mais de 100 ms, então continua funcionando. Se o defeito persistir, aumente o tempo.",
                FontSize = 11.5, Foreground = Cores.B("#6B7383"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 10) });

            // Test pad: counts the clicks that actually get through.
            testeTexto.FontSize = 12.5; testeTexto.Foreground = Cores.B("#B4BCC8"); testeTexto.TextAlignment = TextAlignment.Center;
            var area = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 16, 12, 16), Background = Cores.B("#171A21"),
                BorderBrush = Cores.B("#343A46"), BorderThickness = new Thickness(1), Child = testeTexto, Cursor = Cursors.Hand };
            area.MouseDown += delegate { cliquesTeste++; Atualizar(); };
            area.ToolTip = "Clique aqui uma vez de cada vez: cada clique deve somar 1";
            corpo.Children.Add(area);

            var rodape = new Grid { Margin = new Thickness(2, 12, 0, 0) };
            rodape.ColumnDefinitions.Add(new ColumnDefinition());
            rodape.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var inicio = new CheckBox { Content = "Iniciar com o Windows", Foreground = Cores.B("#B4BCC8"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, IsChecked = Inicializacao.Ativa };
            inicio.Checked += delegate { Inicializacao.Ativa = true; };
            inicio.Unchecked += delegate { Inicializacao.Ativa = false; };
            rodape.Children.Add(inicio);
            var sairBtn = BotaoBase(new TextBlock { Text = "Sair", FontSize = 12.5, Foreground = Cores.B("#C9D1DC") }, delegate { sair(); });
            sairBtn.Padding = new Thickness(14, 6, 14, 6); Grid.SetColumn(sairBtn, 1); rodape.Children.Add(sairBtn);
            corpo.Children.Add(rodape);
            Content = raiz;
            Atualizar();
        }

        int Mascara() { int m = 0; for (int b = 0; b < Filtro.Botoes; b++) if (filtro.Protegido[b]) m |= 1 << b; return m; }

        public void Atualizar() {
            int total = filtro.Bloqueados.Sum();
            var verde = Cores.Hex("#34D399"); var cinza = Cores.Hex("#7C8594");
            var cor = filtro.Ligado ? verde : cinza;
            contador.Text = total.ToString(); contador.Foreground = new SolidColorBrush(cor);
            var porBotao = Enumerable.Range(0, Filtro.Botoes).Where(b => filtro.Bloqueados[b] > 0).Select(b => Filtro.NomesBotoes[b] + " " + filtro.Bloqueados[b]);
            detalhe.Text = (total == 1 ? "clique duplo falso bloqueado" : "cliques duplos falsos bloqueados") + (total > 0 ? " (" + string.Join(", ", porBotao) + ")" : "");
            estado.Text = filtro.Ligado ? "Ligado" : "Pausado"; estado.Foreground = new SolidColorBrush(cor);
            estadoPilula.Background = new SolidColorBrush(Color.FromArgb(38, cor.R, cor.G, cor.B));
            var protegidos = Enumerable.Range(0, Filtro.Botoes).Where(b => filtro.Protegido[b]).Select(b => Filtro.NomesBotoes[b].ToLower()).ToList();
            subtitulo.Text = filtro.Ligado ? "Protegendo " + (protegidos.Count == 1 ? "o botão " : "os botões ") + string.Join(", ", protegidos) + " · " + filtro.Limite + " ms" : "Proteção pausada";
            testeTexto.Text = cliquesTeste == 0 ? "Área de teste: clique aqui" : "Área de teste: " + cliquesTeste + (cliquesTeste == 1 ? " clique recebido" : " cliques recebidos");
        }

        // One settings row: label on the left, a pill on the right that cycles through the options.
        UIElement Ajuste(string rotulo, Func<string> valor, Action proximo, Action aoMudar) {
            var g = new Grid { Margin = new Thickness(2, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = rotulo, FontSize = 12.5, Foreground = Cores.B("#B4BCC8"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
            var texto = new TextBlock { Text = valor(), FontSize = 12, Foreground = Brushes.White };
            var pilula = new Border { CornerRadius = new CornerRadius(10), Background = Cores.B("#2A303B"), Padding = new Thickness(12, 5, 12, 5), Child = texto };
            var b = BotaoBase(pilula, delegate { proximo(); Config.Salvar(filtro); texto.Text = valor(); aoMudar(); });
            b.ToolTip = "Clique para mudar"; b.Padding = new Thickness(0);
            AutomationProperties.SetName(b, rotulo);
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return g;
        }

        public void Posicionar() {
            var area = SystemParameters.WorkArea;
            double baixo = area.Bottom;
            if (area.Height >= SystemParameters.PrimaryScreenHeight - 1) baixo -= 52; // auto-hidden taskbar: keep clear of it
            UpdateLayout();
            double h = ActualHeight > 0 ? ActualHeight : 420;
            Left = area.Right - Width - 4; Top = baixo - h - 4;
        }

        static Button BotaoIcone(string glifo, string dica, RoutedEventHandler acao) {
            var b = BotaoBase(new TextBlock { Text = glifo, FontFamily = Icones, FontSize = 14, Foreground = Cores.B("#C9D1DC") }, acao);
            b.Width = 34; b.Height = 34; b.ToolTip = dica; AutomationProperties.SetName(b, dica);
            return b;
        }

        // Flat rounded button with hover highlight; keyboard focusable for accessibility.
        static Button BotaoBase(UIElement conteudo, RoutedEventHandler acao) {
            var t = new ControlTemplate(typeof(Button));
            var borda = new FrameworkElementFactory(typeof(Border), "b");
            borda.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            borda.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borda.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borda.AppendChild(cp); t.VisualTree = borda;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, Cores.B("#2D323D")));
            t.Triggers.Add(hover);
            var b = new Button { Content = conteudo, Template = t, Background = Cores.B("#00000000"), Cursor = Cursors.Hand };
            b.Click += acao;
            return b;
        }
    }

    static class Inicializacao {
        const string Chave = @"Software\Microsoft\Windows\CurrentVersion\Run", Nome = "AntiDuploClique";
        // Windows 11 skips Run entries that are not marked as enabled here (the toggle in Settings > Apps > Startup).
        const string Aprovados = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        public static bool Ativa {
            get {
                using (var k = Registry.CurrentUser.OpenSubKey(Chave))
                using (var a = Registry.CurrentUser.OpenSubKey(Aprovados)) {
                    var marca = a == null ? null : a.GetValue(Nome) as byte[];
                    return k != null && k.GetValue(Nome) != null && (marca == null || marca.Length == 0 || (marca[0] & 1) == 0); // odd = turned off by the user
                }
            }
            set {
                using (var k = Registry.CurrentUser.CreateSubKey(Chave))
                using (var a = Registry.CurrentUser.CreateSubKey(Aprovados)) {
                    if (value) {
                        k.SetValue(Nome, "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --bandeja");
                        a.SetValue(Nome, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                    } else { k.DeleteValue(Nome, false); a.DeleteValue(Nome, false); }
                }
            }
        }
    }

    // Self-check of the click filter: AntiDuploClique.exe --teste
    static class Teste {
        static void Certo(bool c, string m) { if (!c) throw new Exception("falhou: " + m); }
        public static int Rodar() {
            try {
                var f = new Filtro(); // left button, 60 ms
                Certo(!f.Bloquear(0, true, 1000) && !f.Bloquear(0, false, 1080), "primeiro clique passa");
                Certo(f.Bloquear(0, true, 1100) && f.Bloquear(0, false, 1150), "repique em 20 ms é bloqueado, com a soltura");
                Certo(!f.Bloquear(0, true, 1300) && !f.Bloquear(0, false, 1380), "clique 150 ms depois passa");
                Certo(!f.Bloquear(0, true, 1500), "duplo clique humano (120 ms) passa");
                Certo(!f.Bloquear(0, false, 1560), "soltura normal passa");
                Certo(!f.Bloquear(1, true, 1570) && !f.Bloquear(1, false, 1580) && !f.Bloquear(1, true, 1590), "botão direito não protegido passa");
                f.Ligado = false; Certo(!f.Bloquear(0, true, 1570), "pausado não bloqueia");
                f.Ligado = true; f.Bloquear(0, false, 0xFFFFFFF0);
                Certo(f.Bloquear(0, true, 0x10), "relógio que dá a volta ainda conta 32 ms");
                Certo(f.Bloqueados[0] == 2, "contador");
                int b; bool d;
                Certo(Gancho.Botao(0x20B, 2u << 16, out b, out d) && b == 4 && d, "botão avançar");
                Certo(Gancho.Botao(0x205, 0, out b, out d) && b == 1 && !d, "soltar direito");
                Console.WriteLine("OK"); return 0;
            } catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}
