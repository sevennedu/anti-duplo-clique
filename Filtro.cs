using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AntiDuploClique {
    // Decides which mouse events are switch bounce ("chatter"): a new press of the same button arriving
    // less than Limite ms after it was released. The bounced press and its release are both swallowed.
    // shortcut: a bounce while holding the button (dragging) still lets the early release through; fixing that
    // needs delaying every release and re-injecting it, add it if users report broken drags.
    class Filtro {
        public const int Botoes = 5; // left, right, middle, back, forward
        public static readonly string[] NomesBotoes = { "Esquerdo", "Direito", "Meio", "Voltar", "Avançar" };
        public int Limite = 60;
        public bool Ligado = true;
        public readonly bool[] Protegido = { true, false, false, false, false };
        public readonly int[] Bloqueados = new int[Botoes];
        readonly uint[] soltoEm = new uint[Botoes];
        readonly bool[] jaSoltou = new bool[Botoes], engolindo = new bool[Botoes];

        // tempo: the event's own millisecond timestamp (wraps around, hence the unchecked subtraction).
        public bool Bloquear(int botao, bool desce, uint tempo) {
            if (!Ligado || !Protegido[botao]) { engolindo[botao] = false; return false; }
            if (desce) {
                if (jaSoltou[botao] && unchecked(tempo - soltoEm[botao]) < (uint)Limite) {
                    engolindo[botao] = true; Bloqueados[botao]++; return true;
                }
                return false;
            }
            if (engolindo[botao]) { engolindo[botao] = false; return true; } // release of the swallowed press
            soltoEm[botao] = tempo; jaSoltou[botao] = true; return false;
        }
    }

    // Low-level mouse hook on its own thread, so a busy window never slows the mouse down.
    static class Gancho {
        delegate IntPtr Proc(int code, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] struct Info { public int x, y; public uint dados, flags, tempo; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out Msg m, IntPtr h, uint a, uint b);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        static Proc proc; // kept alive so the GC never collects the callback
        static Filtro filtro;
        static Action<int> aoBloquear;

        public static void Iniciar(Filtro f, Action<int> bloqueou) {
            filtro = f; aoBloquear = bloqueou; proc = Chamada;
            var t = new Thread(() => {
                if (SetWindowsHookEx(14, proc, GetModuleHandle(null), 0) == IntPtr.Zero) { Log.Erro("gancho do mouse falhou: " + Marshal.GetLastWin32Error()); return; }
                Msg m; while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
            });
            t.IsBackground = true; t.Priority = ThreadPriority.Highest; t.Start();
        }

        static IntPtr Chamada(int code, IntPtr wParam, IntPtr lParam) {
            if (code >= 0) {
                var i = (Info)Marshal.PtrToStructure(lParam, typeof(Info));
                int botao; bool desce;
                if ((i.flags & 1) == 0 && Botao((int)wParam, i.dados, out botao, out desce) && filtro.Bloquear(botao, desce, i.tempo)) { // skip injected input
                    if (desce) aoBloquear(botao);
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        public static bool Botao(int msg, uint dados, out int botao, out bool desce) {
            desce = msg == 0x201 || msg == 0x204 || msg == 0x207 || msg == 0x20B;
            switch (msg) {
                case 0x201: case 0x202: botao = 0; return true;
                case 0x204: case 0x205: botao = 1; return true;
                case 0x207: case 0x208: botao = 2; return true;
                case 0x20B: case 0x20C: botao = (dados >> 16) == 2 ? 4 : 3; return true;
                default: botao = -1; return false;
            }
        }
    }

    // User choices, saved as key=value lines next to the exe.
    static class Config {
        public static readonly int[] Limites = { 30, 45, 60, 80, 100 };
        static string Arquivo { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini"); } }

        public static void Carregar(Filtro f) {
            try {
                if (!File.Exists(Arquivo)) return;
                foreach (var linha in File.ReadAllLines(Arquivo)) {
                    var p = linha.Split('='); int v;
                    if (p.Length != 2 || !int.TryParse(p[1], out v)) continue;
                    if (p[0] == "limite" && Array.IndexOf(Limites, v) >= 0) f.Limite = v;
                    if (p[0] == "ligado") f.Ligado = v == 1;
                    if (p[0] == "botoes") for (int b = 0; b < Filtro.Botoes; b++) f.Protegido[b] = (v >> b & 1) == 1;
                }
            } catch (Exception e) { Log.Erro(e); }
        }

        public static void Salvar(Filtro f) {
            int botoes = 0; for (int b = 0; b < Filtro.Botoes; b++) if (f.Protegido[b]) botoes |= 1 << b;
            try { File.WriteAllLines(Arquivo, new[] { "limite=" + f.Limite, "ligado=" + (f.Ligado ? 1 : 0), "botoes=" + botoes }); }
            catch (Exception e) { Log.Erro(e); }
        }
    }

    static class Log {
        public static void Erro(object e) {
            try {
                var f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "erros.log");
                if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f); // keep the log small
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + e + Environment.NewLine);
            } catch { }
        }
    }
}
