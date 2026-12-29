// Settings for Logitech MX Master mice: play/pause on the buttons, thumb wheel as volume,
// smooth scrolling and an adjustable ratchet, without Logi Options+.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using Dic = System.Collections.Generic.Dictionary<string, object>;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("SimpleMouseControl")]
[assembly: AssemblyProduct("SimpleMouseControl")]
[assembly: AssemblyVersion("1.0.6.0")]
[assembly: AssemblyFileVersion("1.0.6.0")]

/* Portuguese when Windows is in Portuguese, English everywhere else (--lang en or --lang pt forces one) */
static class Idioma
{
    public static readonly bool PT = Escolher();
    static bool Escolher()
    {
        var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "--lang");
        return (i > 0 && i + 1 < a.Length ? a[i + 1] : System.Globalization.CultureInfo.CurrentUICulture.Name).StartsWith("pt", StringComparison.OrdinalIgnoreCase);
    }
    public static string T(string pt, string en) { return PT ? pt : en; }
}

static class Nativo
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string nome);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool ChangeWindowMessageFilter(int msg, int acao);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string classe, string titulo);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(int de, int para, bool ligar);
    [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
    public static void PegarFoco(IntPtr h)
    {
        if (GetForegroundWindow() == h) return;
        int outra = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero), minha = GetCurrentThreadId();
        AttachThreadInput(minha, outra, true); SetForegroundWindow(h); AttachThreadInput(minha, outra, false);
    }
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint dado, UIntPtr extra);
}

/* asks GitHub every hour whether there is a newer release; it installs it by itself (setting on, window closed) or with the Update button */
static class Atualizacao
{
    public const string PROJETO = "https://github.com/lealbbruno/SimpleMouseControl", PAGINA = PROJETO + "/releases/latest";
    public static readonly Version Versao = Assembly.GetExecutingAssembly().GetName().Version;
    public static volatile string Estado = ""; // procurando (checking), atual (up to date), nova (newer one available), erro, baixando (updating) or falhou (update failed)
    public static volatile string Nova = ""; // the newer version, like "1.0.5"
    static DateTime ultima = DateTime.MinValue; static int quieto;

    // opening the window also looks, at most once an hour
    public static void AoAbrir(Action achou)
    {
        if ((DateTime.UtcNow - ultima).TotalHours < 1 || Estado == "procurando" || Estado == "baixando" || Interlocked.Exchange(ref quieto, 1) == 1) return;
        System.Threading.Tasks.Task.Run(() =>
        {
            try { string antes = Estado; Procurar(); if (Estado == "nova") achou(); else if (Estado == "erro") Estado = antes; }
            finally { quieto = 0; }
        });
    }

    public static void ProcurarAgora(Action mudou)
    {
        if (Estado == "procurando") return;
        Estado = "procurando"; mudou();
        System.Threading.Tasks.Task.Run(() => { Procurar(); mudou(); });
    }
    public static void Iniciar(Action achou)
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                if ((DateTime.UtcNow - ultima).TotalHours >= 1 && Estado != "baixando")
                {
                    string antes = Estado; Procurar();
                    if (Estado == "nova") achou(); else Estado = antes; // only speaks up when there is something new
                }
                // "Update automatically": a new version is installed as soon as the window is closed; the program comes back in the tray
                try { if (Estado == "nova" && Sozinho != null && Sozinho()) { Log.Escrever("update: installing by itself"); Instalar(achou, false); } }
                catch (Exception e) { Log.Escrever("update: " + e.Message); }
                Thread.Sleep(600000); // every 10 minutes; without internet, the daily check simply tries again later
            }
        });
        t.IsBackground = true; t.Start();
    }
    /* the Update button: downloads the installer of the latest release and runs it without windows; the installer closes
       this program, replaces the files (shortcuts and icons included) and opens it again. Any failure falls back to the page */
    public static Func<bool> Sozinho; // may it update by itself right now (setting on, window closed)
    public static void Instalar(Action mudou, bool abrir = true)
    {
        if (Estado == "baixando") return;
        Estado = "baixando"; mudou();
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                string setup = Path.Combine(Path.GetTempPath(), "SimpleMouseControl-Setup-" + (Nova == "" ? "novo" : Nova) + ".exe");
                using (var w = new System.Net.WebClient()) { w.Headers.Add("User-Agent", "SimpleMouseControl"); w.DownloadFile(PROJETO + "/releases/latest/download/SimpleMouseControl-Setup.exe", setup); }
                // only a real installer of a newer version runs
                var info = FileVersionInfo.GetVersionInfo(setup); Version v;
                bool teste = Array.IndexOf(Environment.GetCommandLineArgs(), "--teste-atualizar") > 0; // checks the download, installs nothing
                bool certo = new FileInfo(setup).Length > 500000 && Version.TryParse((info.FileVersion ?? "").Trim(), out v) && (new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0)) > Versao || teste);
                if (!certo) throw new Exception("the download is not a newer installer (" + info.FileVersion + ")");
                if (!abrir && (Sozinho == null || !Sozinho())) { Estado = "nova"; File.Delete(setup); Log.Escrever("update: panel opened or setting turned off, installing later"); mudou(); return; } // the window opened during the download
                if (teste) { Log.Escrever("TESTE update: downloaded " + info.FileVersion + ", " + new FileInfo(setup).Length + " bytes, would run it now"); File.Delete(setup); return; }
                Log.Escrever("update: installing " + info.FileVersion);
                using (var instalador = Process.Start(new ProcessStartInfo(setup, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /abrir=" + (abrir ? "--open" : "--bandeja")) { UseShellExecute = false }))
                {
                    // a working installer closes this program; still here after it ends (or after 5 minutes) means it failed
                    bool acabou = instalador.WaitForExit(300000);
                    throw new Exception(acabou ? "the installer ended without updating (code " + instalador.ExitCode + ")" : "the installer took too long");
                }
            }
            catch (Exception e) { Estado = "falhou"; Log.Escrever("update: " + e.Message); mudou(); }
        });
    }
    static void Procurar()
    {
        try { Estado = TemNova() ? "nova" : "atual"; ultima = DateTime.UtcNow; }
        catch (Exception e) { Estado = "erro"; Log.Escrever("update: " + e.Message); }
    }
    static bool TemNova()
    {
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
        // the page redirects to the latest release; unlike the API, it has no hourly limit per address
        var w = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(PAGINA);
        w.Method = "HEAD"; w.AllowAutoRedirect = false; w.UserAgent = "SimpleMouseControl"; w.Timeout = 15000;
        using (var r = w.GetResponse())
        {
            string destino = r.Headers["Location"] ?? "", tag = destino.Substring(destino.LastIndexOf('/') + 1).TrimStart('v'); Version v;
            bool tem = Version.TryParse(tag + ".0", out v) && v > Versao;
            Nova = tem ? tag : "";
            return tem;
        }
    }
}

static class Log
{
    public static string Pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleMouseControl");
    public static void Escrever(string t)
    {
        try
        {
            Directory.CreateDirectory(Pasta);
            string f = Path.Combine(Pasta, "log.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("dd/MM HH:mm:ss ") + t + Environment.NewLine);
        }
        catch { }
    }
}


/* paired Bluetooth devices, to show which mice exist and their battery */
static class Listas
{
    static T Esperar<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        for (int i = 0; op.Status == Windows.Foundation.AsyncStatus.Started && i < 500; i++) Thread.Sleep(20);
        return op.GetResults();
    }
    public static List<Dic> Bluetooth()
    {
        var achados = new Dictionary<string, Dic>();
        var seletores = new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) };
        for (int i = 0; i < 2; i++)
            foreach (var d in Esperar(DeviceInformation.FindAllAsync(seletores[i], new[] { "System.Devices.Aep.IsConnected", "System.Devices.Aep.DeviceAddress" })))
            {
                object c; bool ligado = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out c) && c is bool && (bool)c;
                if (d.Name == "") continue;
                object e; string end = d.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out e) ? Convert.ToString(e) : "";
                if (!achados.ContainsKey(d.Name)) achados[d.Name] = new Dic { { "nome", d.Name }, { "ligado", ligado }, { "audio", i == 0 }, { "end", end } };
                else if (ligado) achados[d.Name]["ligado"] = true;
            }
        var pilhas = BateriaBluetooth.Ler();
        foreach (var x in achados)
        {
            object[] p;
            if (pilhas.TryGetValue(x.Key, out p)) { x.Value["bateria"] = p[0]; x.Value["lida"] = p[1]; }
        }
        var lista = new List<Dic>(achados.Values);
        lista.Sort((a, b) => (bool)a["ligado"] != (bool)b["ligado"] ? ((bool)a["ligado"] ? -1 : 1) : string.Compare((string)a["nome"], (string)b["nome"]));
        return lista;
    }
}

/* Bluetooth device battery: the same figure shown in Windows Settings */
static class BateriaBluetooth
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public int tamanho; public Guid classe; public int inst; public IntPtr r; }
    [StructLayout(LayoutKind.Sequential)] struct ChaveProp { public Guid conjunto; public int id; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(IntPtr classe, string enumerador, IntPtr janela, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInfo(IntPtr lista, int i, ref Info d);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceRegistryProperty(IntPtr lista, ref Info d, int prop, out int tipo, byte[] buf, int tam, out int preciso);
    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDevicePropertyW")] static extern bool SetupDiGetDeviceProperty(IntPtr lista, ref Info d, ref ChaveProp k, out int tipo, byte[] buf, int tam, out int preciso, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr lista);

    static byte[] Prop(IntPtr lista, ref Info d, int id)
    {
        var k = new ChaveProp { conjunto = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), id = id };
        var b = new byte[16]; int tipo, n;
        return SetupDiGetDeviceProperty(lista, ref d, ref k, out tipo, b, b.Length, out n, 0) ? b : null;
    }

    // device name -> [percentage, when it was read]
    public static Dictionary<string, object[]> Ler()
    {
        var r = new Dictionary<string, object[]>();
        foreach (var enumerador in new[] { "BTHENUM", "BTHLE" })
        {
            IntPtr lista = SetupDiGetClassDevs(IntPtr.Zero, enumerador, IntPtr.Zero, 4);
            if (lista == new IntPtr(-1)) continue;
            var d = new Info(); d.tamanho = Marshal.SizeOf(typeof(Info));
            for (int i = 0; SetupDiEnumDeviceInfo(lista, i, ref d); i++)
            {
                var nivel = Prop(lista, ref d, 2); if (nivel == null || nivel[0] > 100) continue;
                var nome = new byte[512]; int tipo, n;
                if (!SetupDiGetDeviceRegistryProperty(lista, ref d, 12, out tipo, nome, nome.Length, out n)) continue;
                string s = Encoding.Unicode.GetString(nome, 0, Math.Max(0, n - 2)).TrimEnd('\0').Replace(" Hands-Free AG", "");
                var data = Prop(lista, ref d, 7); string quando = "";
                if (data != null) { long f = BitConverter.ToInt64(data, 0); if (f > 0) quando = DateTime.FromFileTime(f).ToString("dd/MM HH:mm"); }
                r[s] = new object[] { (int)nivel[0], quando };
            }
            SetupDiDestroyDeviceInfoList(lista);
        }
        return r;
    }
}

/* thumb wheel: becomes the volume while an MX Master is connected */
static class RodaLateral
{
    delegate IntPtr Gancho(int codigo, IntPtr msg, IntPtr dados);
    [StructLayout(LayoutKind.Sequential)] struct Ponto { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct Mouse { public Ponto pt; public int dado, flags, tempo; public IntPtr extra; }
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int tipo, Gancho g, IntPtr modulo, int thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int codigo, IntPtr msg, IntPtr dados);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string nome);
    static IntPtr instalado; static Gancho gancho;
    static double resto; static int sinal;

    public static void Iniciar()
    {
        // own thread: the mouse doesn't stutter if the window is busy
        var t = new Thread(() =>
        {
            gancho = Ver;
            Action instalar = () =>
            {
                if (instalado != IntPtr.Zero) UnhookWindowsHookEx(instalado);
                instalado = SetWindowsHookEx(14, gancho, GetModuleHandle(null), 0);
                if (instalado == IntPtr.Zero) Log.Escrever("thumb wheel: could not watch the mouse");
            };
            instalar();
            // Windows may silently drop the hook when the system stalls: reinstall it from time to time
            var renovar = new Timer(); renovar.Interval = 20000; renovar.Tick += (s, e) => instalar(); renovar.Start();
            Application.Run();
        });
        t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    static IntPtr Ver(int codigo, IntPtr msg, IntPtr dados)
    {
        if (codigo >= 0)
        {
            if (msg.ToInt32() == 0x20E && MouseLogi.Ligado && MouseLogi.Conectado && MouseLogi.Respondendo())
            {
                var w = (Mouse)Marshal.PtrToStructure(dados, typeof(Mouse));
                int delta = (short)(w.dado >> 16);
                // the mouse wheel sends whole steps of 120; touchpads send fractional values and keep scrolling
                if (delta != 0 && delta % 120 == 0)
                {
                    var aj = MouseLogi.EmUso();
                    byte tecla = (delta < 0) != aj.Inverter ? (byte)0xAF : (byte)0xAE;
                    double novo = Math.Abs(delta) / 120.0 * aj.Volume / 40.0;
                    if (Math.Sign(delta) != sinal) { resto = 0; sinal = Math.Sign(delta); }
                    resto += novo;
                    int passos = Math.Min(10, (int)resto); resto -= passos;
                    ThreadPool.QueueUserWorkItem(o =>
                    {
                        for (int i = 0; i < passos; i++) { Nativo.keybd_event(tecla, 0, 1, UIntPtr.Zero); Nativo.keybd_event(tecla, 0, 3, UIntPtr.Zero); }
                    });
                    return new IntPtr(1);
                }
            }
        }
        return CallNextHookEx(IntPtr.Zero, codigo, msg, dados);
    }
}

/* Logitech MX mouse (HID++): the gesture and top buttons play/pause, and the DPI is kept */
static class MouseLogi
{
    [StructLayout(LayoutKind.Sequential)] struct Itf { public int size; public Guid g; public int flags; public IntPtr r; }
    [StructLayout(LayoutKind.Sequential)] struct Caps { public short usage, page, inLen, outLen, featLen; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public short[] resto; }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out Caps c);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr l, IntPtr d, ref Guid g, int i, ref Itf itf);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")] static extern bool Detalhe(IntPtr l, ref Itf itf, IntPtr det, int tam, out int preciso, IntPtr d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint acesso, int share, IntPtr s, int cria, int flags, IntPtr t);

    public static volatile bool Ligado = true;
    public static volatile bool Conectado, FecharOptions;
    public static volatile int Versao;

    public class Ajustes
    {
        public int Dpi = 3050, Volume = 40, Forca = 100, Limiar = 8; // Limiar: spin that releases the ratchet (lower = releases more easily)
        public bool Gestos = true, Topo = true, Polegar = true, Suave = true, Soltar = true, Inverter;
    }
    static readonly Dictionary<string, Ajustes> ajustes = new Dictionary<string, Ajustes>();
    public static Ajustes De(string nome)
    {
        lock (ajustes)
        {
            Ajustes a;
            if (!ajustes.TryGetValue(nome, out a)) ajustes[nome] = a = new Ajustes { Dpi = nome.Contains("2S") ? 2400 : 3050 };
            return a;
        }
    }
    public static void Definir(string nome, Ajustes a) { lock (ajustes) ajustes[nome] = a; Versao++; }
    public static Ajustes EmUso() { Info i; return De(Atual(out i)); }

    public class Info { public DateTime Visto, Usado; public bool Forca, Polegar, Receptor; public int Bateria = -1; }
    static readonly Dictionary<string, Info> vistos = new Dictionary<string, Info>();
    public static Info Visto(string nome) { lock (vistos) { Info i; return vistos.TryGetValue(nome, out i) ? i : null; } }
    // the same mouse can come and go between Bluetooth and the receiver: the connection that answered last counts
    static void Respondeu(string nome, Info info)
    {
        if ((DateTime.Now - info.Visto).TotalSeconds > 1) lock (vistos) vistos[nome] = info;
        info.Visto = DateTime.Now;
    }
    // false when the receiver is still plugged in but the mouse is off: the wheel of another mouse is left alone
    public static bool Respondendo()
    {
        lock (vistos) foreach (var p in vistos) if ((DateTime.Now - p.Value.Visto).TotalSeconds < 20) return true;
        return false;
    }
    // name -> connection of the mice that are answering now
    public static Dictionary<string, Info> Ativos()
    {
        var r = new Dictionary<string, Info>();
        lock (vistos) foreach (var p in vistos) if ((DateTime.Now - p.Value.Visto).TotalSeconds < 20) r[p.Key] = p.Value;
        return r;
    }
    // the one in use is the mouse whose buttons or wheel were touched last; before that, the one that answered last
    public static string Atual(out Info info)
    {
        info = null; string nome = "";
        lock (vistos)
            foreach (var p in vistos)
                if ((DateTime.Now - p.Value.Visto).TotalSeconds < 20 && (info == null || p.Value.Usado > info.Usado || p.Value.Usado == info.Usado && p.Value.Visto > info.Visto)) { nome = p.Key; info = p.Value; }
        return nome;
    }

    static List<string> Caminhos()
    {
        var r = new List<string>(); Guid g; HidD_GetHidGuid(out g);
        IntPtr lista = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
        var itf = new Itf(); itf.size = Marshal.SizeOf(typeof(Itf));
        for (int i = 0; SetupDiEnumDeviceInterfaces(lista, IntPtr.Zero, ref g, i, ref itf); i++)
        {
            int n; Detalhe(lista, ref itf, IntPtr.Zero, 0, out n, IntPtr.Zero);
            IntPtr det = Marshal.AllocHGlobal(n); Marshal.WriteInt32(det, 8);
            if (Detalhe(lista, ref itf, det, n, out n, IntPtr.Zero))
            {
                string c = Marshal.PtrToStringUni(IntPtr.Add(det, 4));
                if (c.ToLower().Contains("046d")) r.Add(c);
            }
            Marshal.FreeHGlobal(det);
        }
        SetupDiDestroyDeviceInfoList(lista);
        return r;
    }

    class Conexao : IDisposable
    {
        FileStream fs; int tam; byte[] buf; System.Threading.Tasks.Task<int> leitura;
        readonly Queue<byte[]> guardadas = new Queue<byte[]>(); // button and wheel events that came while waiting for an answer
        public byte Indice = 0xFF; // 0xFF = Bluetooth; 1 to 6 = USB receiver
        public static Conexao Abrir(string caminho)
        {
            var h = CreateFile(caminho, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h.IsInvalid) return null;
            IntPtr pre; Caps c;
            if (!HidD_GetPreparsedData(h, out pre)) { h.Close(); return null; }
            HidP_GetCaps(pre, out c); HidD_FreePreparsedData(pre);
            if ((c.page & 0xFF00) != 0xFF00 || c.outLen < 20) { h.Close(); return null; }
            return new Conexao { tam = c.outLen, fs = new FileStream(h, FileAccess.ReadWrite, c.outLen, true) };
        }
        public void Enviar(byte indice, int funcao, params byte[] args)
        {
            var b = new byte[tam]; b[0] = 0x11; b[1] = Indice; b[2] = indice; b[3] = (byte)((funcao << 4) | 0x07);
            Array.Copy(args, 0, b, 4, args.Length);
            fs.Write(b, 0, b.Length); fs.Flush();
        }
        public byte[] Ler(int ms)
        {
            if (guardadas.Count > 0) return guardadas.Dequeue();
            return LerDireto(ms);
        }
        byte[] LerDireto(int ms)
        {
            if (leitura == null) { buf = new byte[tam]; leitura = fs.ReadAsync(buf, 0, tam); }
            if (!leitura.Wait(ms)) return null;
            int n = leitura.Result; leitura = null;
            if (n <= 0) throw new IOException("mouse disconnected");
            return buf;
        }
        public byte Recurso(int id)
        {
            Enviar(0, 0, (byte)(id >> 8), (byte)id);
            var fim = DateTime.Now.AddSeconds(2);
            while (DateTime.Now < fim) { var r = LerDireto(2000); if (r != null && r[0] == 0x11 && r[1] == Indice && r[2] == 0 && r[3] == 0x07) return r[4]; Guardar(r); }
            return 0;
        }
        public byte[] Perguntar(byte indice, int funcao, params byte[] args)
        {
            Enviar(indice, funcao, args);
            var fim = DateTime.Now.AddSeconds(2);
            while (DateTime.Now < fim)
            {
                var r = LerDireto(2000);
                if (r != null && r[0] == 0x11 && r[1] == Indice && r[2] == indice && r[3] == (byte)((funcao << 4) | 0x07)) return (byte[])r.Clone();
                Guardar(r);
            }
            return null;
        }
        // a notification from this mouse (software id 0) that isn't the answer: kept for the main loop, so no click is lost
        void Guardar(byte[] r)
        {
            if (r != null && r[0] == 0x11 && r[1] == Indice && (r[3] & 0x0F) == 0 && guardadas.Count < 1024) guardadas.Enqueue((byte[])r.Clone());
        }
        public void Dispose() { fs.Dispose(); }
    }

    static readonly HashSet<string> atendidos = new HashSet<string>();
    static int ativos;

    public static void Iniciar()
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    if (Ligado)
                        foreach (var c in Caminhos())
                            // a USB receiver can have up to 6 mice, each one followed on its own; 0xFF = the device itself
                            foreach (byte n in c.ToLower().Contains("00001812") ? new byte[] { 0xFF } : new byte[] { 0xFF, 1, 2, 3, 4, 5, 6 })
                            {
                                string caminho = c, chave = c + "|" + n; byte indice = n;
                                lock (atendidos) { if (!atendidos.Add(chave)) continue; }
                                var a = new Thread(() =>
                                {
                                    try { Atender(caminho, indice); }
                                    catch (Exception e) { Log.Escrever("mouse: " + e.Message); }
                                    lock (atendidos) atendidos.Remove(chave);
                                });
                                a.IsBackground = true; a.Start();
                            }
                }
                catch (Exception e) { Log.Escrever("mouse: " + e.Message); }
                Thread.Sleep(4000);
            }
        });
        t.IsBackground = true; t.Start();
    }

    static void Atender(string caminho, byte indice)
    {
        using (var m = Conexao.Abrir(caminho))
        {
            if (m == null) return;
            m.Indice = indice;
            byte botoes = m.Recurso(0x1B04);
            if (botoes == 0) return;
            byte dpi = m.Recurso(0x2201);
            string nome = Nome(m);
            if (!nome.Contains("MX Master")) return; // keyboards and other devices are left as they are
            nome = nome.Replace("Wireless Mouse ", "");
            var info = new Info { Visto = DateTime.Now, Receptor = indice != 0xFF };
            // ratchet: newer models use 0x2111 (some with adjustable force), the 2S uses 0x2110
            byte catraca = m.Recurso(0x2111), antiga = catraca == 0 ? m.Recurso(0x2110) : (byte)0;
            if (catraca != 0) { var c = m.Perguntar(catraca, 0); info.Forca = c != null && (c[4] & 1) != 0; }
            byte roda = m.Recurso(0x2121); int passos = 8;
            if (roda != 0) { var cap = m.Perguntar(roda, 0); if (cap != null && cap[4] > 0) passos = cap[4]; else roda = 0; }
            var quantos = m.Perguntar(botoes, 0);
            for (int k = 0; quantos != null && k < quantos[4]; k++)
            {
                var c = m.Perguntar(botoes, 1, (byte)k);
                if (c != null && ((c[4] << 8) | c[5]) == 0x01A0) info.Polegar = true;
            }
            Log.Escrever("mouse: features ratchet=" + catraca + " old=" + antiga + " wheel=" + roda);
            lock (vistos) vistos[nome] = info;
            Log.Escrever("mouse: took over the buttons of " + nome + (info.Receptor ? " (receiver, slot " + indice + ")" : "") + (dpi == 0 ? " (no DPI setting)" : ""));
            Interlocked.Increment(ref ativos); Conectado = true;
            info.Visto = DateTime.Now;
            try { Escutar(m, botoes, dpi, nome, info, catraca, antiga, roda, passos); }
            finally { if (Interlocked.Decrement(ref ativos) == 0) Conectado = false; }
        }
    }

    static string Nome(Conexao m)
    {
        byte rec = m.Recurso(0x0005); if (rec == 0) return "";
        var tamanho = m.Perguntar(rec, 0); if (tamanho == null) return "";
        int total = tamanho[4]; var s = new StringBuilder();
        while (s.Length < total)
        {
            var p = m.Perguntar(rec, 1, (byte)s.Length); if (p == null) break;
            for (int i = 4; i < p.Length && s.Length < total; i++) s.Append((char)p[i]);
        }
        return s.ToString();
    }

    // 0x00C3 = gesture button, 0x00C4 = top button, 0x01A0 = MX Master 4 thumb panel
    static readonly int[] PlayPause = { 0x00C3, 0x00C4, 0x01A0 };

    static void Escutar(Conexao m, byte botoes, byte dpi, string nome, Info info, byte catraca, byte antiga, byte roda, int passos)
    {
        int sobra = 0, versao = Versao; bool desviada = false;
        byte pilha = m.Recurso(0x1004), pilhaAntiga = pilha == 0 ? m.Recurso(0x1000) : (byte)0; DateTime lerPilha = DateTime.MinValue;
            var apertados = new List<int>(); DateTime renovar = DateTime.MinValue;
            while (Ligado)
            {
                if (versao != Versao) { versao = Versao; renovar = DateTime.MinValue; } // changed in the window: apply now
                if (DateTime.Now > renovar)
                {
                    // repeated from time to time: turning the mouse off erases these settings
                    // one request at a time, waiting for the answer: the mouse drops some when they come in a burst
                    var aj = De(nome);
                    // the receiver stays connected when the mouse is turned off: tries again soon, to take over as soon as it's back
                    if (info.Receptor && m.Perguntar(0, 1, 0, 0, 0x5A) == null) { renovar = DateTime.Now.AddSeconds(1); continue; }
                    Respondeu(nome, info);
                    if (DateTime.Now > lerPilha)
                    {
                        var b = pilha != 0 ? m.Perguntar(pilha, 1) : pilhaAntiga != 0 ? m.Perguntar(pilhaAntiga, 0) : null;
                        if (b != null && b[4] > 0 && b[4] <= 100) info.Bateria = b[4];
                        lerPilha = DateTime.Now.AddMinutes(2);
                    }
                    foreach (var cid in PlayPause)
                        if (cid != 0x01A0 || info.Polegar) m.Perguntar(botoes, 3, (byte)(cid >> 8), (byte)cid, (byte)((cid == 0x00C3 ? aj.Gestos : cid == 0x00C4 ? aj.Topo : aj.Polegar) ? 0x03 : 0x02));
                    int d = aj.Dpi;
                    if (dpi != 0) m.Perguntar(dpi, 3, 0, (byte)(d >> 8), (byte)d);
                    // mode 2 = ratchet on; "solta" is the spin speed that frees the wheel (255 = never)
                    byte solta = (byte)(aj.Soltar ? aj.Limiar : 255);
                    // writing it makes the motor click under the finger: reads first and writes only if the mouse lost it (turned off, for example)
                    byte[] lida = catraca != 0 ? m.Perguntar(catraca, 1) : antiga != 0 ? m.Perguntar(antiga, 0) : null;
                    bool igual = lida != null && lida[5] == solta && (catraca == 0 || !info.Forca || lida[6] == (byte)aj.Forca);
                    if ((catraca != 0 || antiga != 0) && !igual)
                    {
                        byte[] feito = catraca != 0 ? m.Perguntar(catraca, 2, 2, solta, (byte)aj.Forca) : m.Perguntar(antiga, 1, 2, solta, solta);
                        Log.Escrever("mouse: ratchet release=" + solta + " written to " + nome + (lida == null ? " (no reading)" : " (it had " + lida[5] + ")") + (feito == null ? ", NO answer" : ", confirmed " + feito[5]));
                    }
                    // smooth scrolling: the wheel reports to the app in small steps (3 = diverted + high resolution)
                    if (roda != 0 && (aj.Suave || desviada)) { m.Perguntar(roda, 2, (byte)(aj.Suave ? 3 : 0)); desviada = aj.Suave; }
                    renovar = DateTime.Now.AddSeconds(8);
                }
                var r = m.Ler(1000);
                if (r != null && r[0] == 0x11 && r[1] == m.Indice) Respondeu(nome, info);
                if (r != null && r[0] == 0x11 && r[1] == m.Indice && r[3] == 0x00 && (r[2] == botoes || (roda != 0 && r[2] == roda))) info.Usado = DateTime.Now;
                if (r != null && r[0] == 0x11 && r[1] == m.Indice && roda != 0 && r[2] == roda && r[3] == 0x00)
                {
                    sobra += (short)((r[5] << 8) | r[6]) * 120;
                    int delta = sobra / passos; sobra -= delta * passos;
                    if (delta != 0) Nativo.mouse_event(0x0800, 0, 0, unchecked((uint)delta), UIntPtr.Zero);
                    continue;
                }
                if (r == null || r[0] != 0x11 || r[1] != m.Indice || r[2] != botoes || r[3] != 0x00) continue; // only button-press notifications
                var agora = new List<int>();
                for (int i = 4; i + 1 < 12; i += 2) { int cid = (r[i] << 8) | r[i + 1]; if (cid != 0) agora.Add(cid); }
                foreach (var cid in agora)
                    if (Array.IndexOf(PlayPause, cid) >= 0 && !apertados.Contains(cid))
                    {
                        Nativo.keybd_event(0xB3, 0, 1, UIntPtr.Zero); Nativo.keybd_event(0xB3, 0, 3, UIntPtr.Zero);
                    }
                apertados = agora;
            }
            // puts the wheel and the buttons back to normal
            if (desviada) m.Enviar(roda, 2, 0);
            foreach (var cid in PlayPause) m.Enviar(botoes, 3, (byte)(cid >> 8), (byte)cid, 0x02);
    }
}

/* Mouse without Borders: that program runs as administrator, and Windows blocks simulated scrolling and keys
   sent to it by a regular program. When it is in use, "Start with Windows" uses a scheduled task, which opens this one
   as administrator without asking every time */
static class Tarefa
{
    static readonly string Nome = "SimpleMouseControl (" + Environment.UserName + ")"; // the installer uses the same name
    public static readonly bool Admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    public static volatile bool Existe;

    // is Mouse without Borders running as administrator? (the one in PowerToys usually isn't, and then nothing is needed)
    public static bool Precisa()
    {
        bool sim = false;
        foreach (var nome in new[] { "MouseWithoutBorders", "PowerToys.MouseWithoutBorders" })
            foreach (var p in Process.GetProcessesByName(nome))
                using (p)
                    try { var h = p.Handle; sim |= Admin; } // as administrator there is no way to be refused: assumes it is
                    catch (System.ComponentModel.Win32Exception) { sim = true; } // refused: it has more rights than this program
                    catch (InvalidOperationException) { } // just closed
        return sim;
    }
    static bool certa; // points to the copy running now

    static dynamic Pegar()
    {
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect();
        try { return s.GetFolder("\\").GetTask(Nome); } catch (FileNotFoundException) { return null; }
    }
    public static void Ler()
    {
        try
        {
            dynamic t = Pegar(); string xml = t == null ? "" : (string)t.Xml;
            Existe = t != null && (bool)t.Enabled;
            certa = xml.Contains("<Command>" + Comando + "</Command>") && xml.Contains("--tarefa");
        }
        catch (Exception e) { Existe = false; Log.Escrever("task: " + e.Message); }
    }
    static string Comando { get { return System.Security.SecurityElement.Escape("\"" + Application.ExecutablePath + "\"").Replace("&quot;", "\"").Replace("&apos;", "'"); } }

    public static bool Rodar()
    {
        try { dynamic t = Pegar(); if (t == null) return false; t.Run(null); return true; }
        catch (Exception e) { Log.Escrever("task: " + e.Message); return false; }
    }
    // after an update to another folder, the task follows the copy running now
    public static void Conferir() { if (Admin && Existe && !certa) Criar(); }

    public static bool Criar()
    {
        string sid = WindowsIdentity.GetCurrent().User.Value, arquivo = Path.Combine(Log.Pasta, "task.xml");
        File.WriteAllText(arquivo, "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
            "<RegistrationInfo><Description>Opens SimpleMouseControl as administrator, to work with Mouse without Borders</Description></RegistrationInfo>" +
            "<Triggers><LogonTrigger><UserId>" + sid + "</UserId></LogonTrigger></Triggers>" +
            "<Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
            "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
            "<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd></IdleSettings><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>" +
            "<Actions Context=\"Author\"><Exec><Command>" + Comando + "</Command><Arguments>--tarefa</Arguments></Exec></Actions></Task>", Encoding.Unicode);
        try { return Agendador("/create /f /tn \"" + Nome + "\" /xml \"" + arquivo + "\"") && Existe; }
        finally { File.Delete(arquivo); }
    }
    public static bool Apagar() { return Agendador("/delete /f /tn \"" + Nome + "\"") && !Existe; }

    // Windows asks for permission, unless this program already runs as administrator
    static bool Agendador(string args)
    {
        var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = !Admin, CreateNoWindow = true };
        if (!Admin) i.Verb = "runas";
        try { using (var p = Process.Start(i)) { p.WaitForExit(); if (p.ExitCode != 0) Log.Escrever("task: schtasks ended with code " + p.ExitCode); Ler(); return p.ExitCode == 0; } }
        catch (System.ComponentModel.Win32Exception e) { Log.Escrever("task: " + e.Message); return false; } // the person said no
    }
}

class Janela : Form
{
    public const string NOME = "SimpleMouseControl";
    const string TEMA_WIN = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run";

    WebView2 web = new WebView2();
    readonly NotifyIcon bandeja = new NotifyIcon();
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly string arquivo = Path.Combine(Log.Pasta, "config.json");
    readonly string teste;
    Dic config = new Dic();
    bool pronto, carregando, webUsado, animando; DateTime escondidoEm = DateTime.MinValue;
    string escolhido; // mouse being adjusted (null = the one in use)
    public bool AbrirAoIniciar;

    public Janela(string teste)
    {
        this.teste = teste;
        Text = NOME;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000);
        ClientSize = new Size(Escala(430), Escala(560));
        BackColor = Color.FromArgb(44, 44, 44);
        web.Dock = DockStyle.Fill; Controls.Add(web);
        CarregarConfig();

        var menu = new ContextMenuStrip();
        var titulo = new ToolStripMenuItem(NOME) { Enabled = false };
        var ligado = new ToolStripMenuItem(Idioma.T("Botões (play/pause) e volume", "Buttons (play/pause) and volume"));
        ligado.Click += (s, e) => Mudar("", "ligado", "");
        var iniciar = new ToolStripMenuItem(Idioma.T("Iniciar com o Windows", "Start with Windows"));
        iniciar.Click += (s, e) => Mudar("", "inicia", "");
        menu.Items.AddRange(new ToolStripItem[] { titulo, new ToolStripSeparator() });
        menu.Items.Add(Idioma.T("Abrir", "Open"), null, (s, e) => Abrir());
        menu.Items.AddRange(new ToolStripItem[] { ligado, iniciar });
        menu.Items.Add(Idioma.T("Sair", "Exit"), null, (s, e) => Sair());
        menu.Opening += (s, e) =>
        {
            MouseLogi.Info info; string nome = MouseLogi.Atual(out info);
            titulo.Text = nome == "" ? Idioma.T("Nenhum mouse MX conectado", "No MX mouse connected") : nome;
            ligado.Checked = Global("ligado", true); iniciar.Checked = Inicia();
        };
        bandeja.ContextMenuStrip = menu; bandeja.Text = NOME;
        bandeja.Icon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"), SystemInformation.SmallIconSize);
        bandeja.Visible = teste == null;
        bandeja.MouseUp += (s, e) =>
        {
            if (e.Button != MouseButtons.Left || (DateTime.Now - escondidoEm).TotalMilliseconds <= 350) return;
            if (pronto && Visible) Esconder(); else Abrir();
        };
        Deactivate += (s, e) =>
        {
            var t = new Timer(); t.Interval = 150;
            t.Tick += (a, b) =>
            {
                t.Stop(); t.Dispose();
                IntPtr f = Nativo.GetForegroundWindow();
                if (teste == null && f != Handle && Nativo.GetAncestor(f, 3) != Handle) Esconder();
            };
            t.Start();
        };
        Shown += (s, e) =>
        {
            try
            {
                // the mouse first: it works even if the window can't be created
                if (teste == null)
                {
                    string desinstalado = Path.Combine(Log.Pasta, "uninstalled");
                    if (!config.ContainsKey("iniciou") || File.Exists(desinstalado)) { EntradaComum(true); config["iniciou"] = true; Salvar(); }
                    try { File.Delete(desinstalado); } catch { }
                    if (Tarefa.Existe) Tarefa.Conferir(); else if (Inicia()) EntradaComum(true); // the copy running now is the one Windows starts (after an update to another folder)
                }
                CarregarMouse();
                MouseLogi.Iniciar(); RodaLateral.Iniciar();
                var fecha = new Timer(); fecha.Interval = 5000;
                fecha.Tick += (a, b) =>
                {
                    if (!MouseLogi.FecharOptions) return;
                    foreach (var pr in Process.GetProcessesByName("logioptionsplus_agent"))
                        try { pr.Kill(); } catch (Exception x) { Log.Escrever("options: " + x.Message); }
                };
                fecha.Start();
                Atualizacao.Sozinho = () => (bool)Invoke((Func<bool>)(() => Global("auto", true) && !(pronto && Visible))); // "Update automatically", window closed
                if (teste == null) Atualizacao.Iniciar(() => BeginInvoke((Action)Enviar));
            }
            catch (Exception x) { Log.Escrever("startup: " + x); MessageBox.Show(x.Message, NOME); Application.Exit(); return; }
            CarregarTela(10);
        };
    }

    /* the page. Right after sign-in WebView2 may fail to start (0x80070490), so it is tried again for about a minute;
       after that, opening the window tries once more */
    async void CarregarTela(int tentativas)
    {
        if (carregando) return;
        carregando = true;
        for (int i = 1; ; i++)
        {
            Exception erro;
            try { await CriarTela(); if (i > 1) Log.Escrever("window: ready on attempt " + i); return; }
            catch (Exception x) { erro = x; }
            Log.Escrever("window: attempt " + i + ": " + (i == 1 ? erro.ToString() : erro.Message));
            if (teste != null) { Application.Exit(); return; }
            Hide();
            if (i >= tentativas)
            {
                carregando = false;
                if (AbrirAoIniciar) { AbrirAoIniciar = false; MessageBox.Show(erro.Message, NOME); } // only if the person asked for the window
                return;
            }
            await System.Threading.Tasks.Task.Delay(Math.Min(i * 2000, 10000));
        }
    }
    async System.Threading.Tasks.Task CriarTela()
    {
        if (webUsado) // a control that failed can't be trusted: starts from a new one
        {
            Controls.Remove(web); web.Dispose();
            web = new WebView2 { Dock = DockStyle.Fill }; Controls.Add(web);
            var h = web.Handle; // the window is hidden, and Windows Forms wouldn't create it yet
        }
        webUsado = true;
        var amb = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Log.Pasta, "webview"));
        await web.EnsureCoreWebView2Async(amb);
        web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        web.CoreWebView2.Settings.AreDevToolsEnabled = false;
        web.CoreWebView2.WebMessageReceived += (a, m) => Receber(m.TryGetWebMessageAsString());
        web.CoreWebView2.NavigationStarting += (a, n) => { if (n.Uri.StartsWith("http")) n.Cancel = true; };
        using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("mouse.html"), Encoding.UTF8))
            web.NavigateToString(r.ReadToEnd().Replace("<html lang=\"en\">", Idioma.PT ? "<html lang=\"pt-BR\">" : "<html lang=\"en\">"));
        if (teste == null) Hide();
    }

    /* configuration */
    void CarregarConfig()
    {
        Directory.CreateDirectory(Log.Pasta);
        if (!File.Exists(arquivo)) return;
        try { config = json.Deserialize<Dic>(File.ReadAllText(arquivo)) ?? new Dic(); }
        catch (Exception e) { Log.Escrever("config: " + e.Message); File.Copy(arquivo, arquivo + ".broken", true); }
    }
    void Salvar() { File.WriteAllText(arquivo, json.Serialize(config)); }
    static Dic D(object o) { return (Dic)o; }
    bool Global(string c, bool padrao) { return config.ContainsKey(c) ? Convert.ToBoolean(config[c]) : padrao; }
    static bool Inicia() { if (Tarefa.Existe) return true; using (var k = Registry.CurrentUser.OpenSubKey(RUN)) return k != null && k.GetValue(NOME) != null; }
    void IniciarComWindows(bool sim)
    {
        if (!sim) { if (!Tarefa.Existe || Tarefa.Apagar()) EntradaComum(false); return; }
        // permission denied: starts the regular way
        if (!Tarefa.Precisa() || !Tarefa.Criar()) { EntradaComum(true); return; }
        EntradaComum(false); // a second entry would open it without administrator
        if (Tarefa.Admin) return;
        // opens again, now through the task
        Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--esperar " + Process.GetCurrentProcess().Id + " --open") { UseShellExecute = false });
        BeginInvoke((Action)Sair);
    }
    static void EntradaComum(bool sim)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RUN)) // a new Windows profile may not have the key yet
            if (sim) k.SetValue(NOME, "\"" + Application.ExecutablePath + "\""); else k.DeleteValue(NOME, false);
    }
    static bool Escuro()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(TEMA_WIN)) return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0; // a new profile may not have the key yet: light
    }

    /* per-mouse settings */
    Dic MousesSalvos()
    {
        if (!config.ContainsKey("mouses")) config["mouses"] = new Dic();
        return D(config["mouses"]);
    }
    static FieldInfo Campo(string k) { return typeof(MouseLogi.Ajustes).GetField(char.ToUpper(k[0]) + k.Substring(1)); }
    MouseLogi.Ajustes LerAjustes(string nome)
    {
        var a = new MouseLogi.Ajustes { Dpi = nome.Contains("2S") ? 2400 : 3050 };
        if (MousesSalvos().ContainsKey(nome))
            foreach (var p in D(MousesSalvos()[nome]))
            {
                var campo = Campo(p.Key);
                if (campo != null) campo.SetValue(a, Convert.ChangeType(p.Value, campo.FieldType));
            }
        return a;
    }
    void CarregarMouse()
    {
        MouseLogi.Ligado = Global("ligado", true); MouseLogi.FecharOptions = Global("options", false);
        foreach (var nome in new[] { "MX Master 2S", "MX Master 3S", "MX Master 4" }) MouseLogi.Definir(nome, LerAjustes(nome));
        foreach (var nome in new List<string>(MousesSalvos().Keys)) MouseLogi.Definir(nome, LerAjustes(nome));
    }
    void Mudar(string nome, string k, string v)
    {
        if (k == "ligado") config["ligado"] = !Global("ligado", true);
        else if (k == "options") config["options"] = !Global("options", false);
        else if (k == "inicia")
        {
            // in the background: Windows may ask for permission
            System.Threading.Tasks.Task.Run(() =>
            {
                try { lock (RUN) IniciarComWindows(!Inicia()); }
                catch (Exception e) { Log.Escrever("start: " + e.Message); }
                BeginInvoke((Action)Enviar);
            });
            return;
        }
        else if (k == "auto") config["auto"] = !Global("auto", true);
        else
        {
            var campo = Campo(k); if (campo == null) return;
            object valor;
            if (campo.FieldType == typeof(bool)) valor = !(bool)campo.GetValue(LerAjustes(nome));
            else
            {
                int min = k == "dpi" ? 200 : k == "volume" ? 10 : 1, max = k == "dpi" ? 8000 : k == "limiar" ? 20 : 100;
                valor = Math.Max(min, Math.Min(max, int.Parse(v)));
            }
            if (!MousesSalvos().ContainsKey(nome)) MousesSalvos()[nome] = new Dic();
            D(MousesSalvos()[nome])[k] = valor;
        }
        Salvar(); CarregarMouse(); Enviar();
    }

    public void Sair()
    {
        MouseLogi.Ligado = false; Thread.Sleep(1500); // time to put the buttons back to normal
        bandeja.Visible = false; Application.Exit();
    }
    // through Explorer: as administrator, the browser would open as administrator too
    static void AbrirPagina(string url) { Process.Start("explorer.exe", "\"" + url + "\""); }

    /* talking to the page */
    void Enviar()
    {
        if (!pronto) return;
        MouseLogi.Info info; string uso = MouseLogi.Atual(out info);
        // with no mouse answering, shows the last one used (or the first saved); none at all: an empty list
        if (uso != "" && Convert.ToString(config.ContainsKey("ultimo") ? config["ultimo"] : "") != uso) { config["ultimo"] = uso; Salvar(); }
        string nome = escolhido ?? (uso != "" ? uso : config.ContainsKey("ultimo") ? Convert.ToString(config["ultimo"]) : MousesSalvos().Keys.Count > 0 ? new List<string>(MousesSalvos().Keys)[0] : "");
        var a = MouseLogi.De(nome == "" ? "MX Master" : nome); var visto = MouseLogi.Visto(nome);
        web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new Dic { { "nome", nome }, { "emUso", uso }, { "nova", Atualizacao.Estado }, { "novaVersao", Atualizacao.Nova }, { "auto", Global("auto", true) }, { "versao", Atualizacao.Versao.ToString(3) }, { "escuro", Escuro() },
            { "temForca", visto != null ? visto.Forca : nome.Contains("MX Master 4") }, { "temPolegar", visto != null ? visto.Polegar : nome.Contains("MX Master 4") },
            { "dpi", a.Dpi }, { "volume", a.Volume }, { "forca", a.Forca }, { "limiar", a.Limiar },
            { "gestos", a.Gestos }, { "topo", a.Topo }, { "polegar", a.Polegar }, { "suave", a.Suave }, { "soltar", a.Soltar }, { "inverter", a.Inverter },
            { "inicia", Inicia() }, { "admin", Tarefa.Existe }, { "bordas", !Tarefa.Existe && Tarefa.Precisa() }, { "options", MouseLogi.FecharOptions }, { "ligado", Global("ligado", true) } }));
    }
    // in the background so the window doesn't freeze
    void EnviarLista()
    {
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var itens = Listas.Bluetooth();
                foreach (var i in itens) if ((bool)i["ligado"]) i["via"] = "bt";
                // Windows only knows the Bluetooth ones; those on the receiver come from the mouse itself
                foreach (var p in MouseLogi.Ativos())
                {
                    var i = itens.Find(x => (string)x["nome"] == p.Key);
                    if (i == null) itens.Add(i = new Dic { { "nome", p.Key } });
                    i["ligado"] = true; i["via"] = p.Value.Receptor ? "receptor" : "bt";
                    if (p.Value.Bateria >= 0) i["bateria"] = p.Value.Bateria;
                }
                string s = new JavaScriptSerializer().Serialize(new Dic { { "lista", "bt" }, { "itens", itens } });
                BeginInvoke((Action)(() => web.CoreWebView2.PostWebMessageAsJson(s)));
            }
            catch (Exception e) { Log.Escrever("list: " + e); }
        });
    }
    void Receber(string texto)
    {
        try
        {
            var m = json.Deserialize<Dic>(texto);
            string a = (string)m["a"], v = m.ContainsKey("v") ? Convert.ToString(m["v"]) : "";
            if (a == "pronto") { pronto = true; Enviar(); if (teste != null) Foto(); else if (AbrirAoIniciar) Abrir(); }
            else if (a == "altura") { ClientSize = new Size(ClientSize.Width, Escala(int.Parse(v))); if (Visible && teste == null && !animando) Posicionar(); }
            else if (a == "atualizar") Enviar();
            else if (a == "lista") EnviarLista();
            else if (a == "mouse") Mudar(Convert.ToString(m["m"]), (string)m["k"], v);
            else if (a == "escolher") { escolhido = v; Enviar(); }
            else if (a == "adicionar") { Process.Start("DevicePairingWizard.exe"); Esconder(); }
            else if (a == "procurar") Atualizacao.ProcurarAgora(() => BeginInvoke((Action)Enviar));
            else if (a == "projeto") { AbrirPagina(Atualizacao.PROJETO); Esconder(); }
            else if (a == "novaversao") Atualizacao.Instalar(() => BeginInvoke((Action)Enviar));
            else if (a == "novapagina") { AbrirPagina(Atualizacao.PAGINA); Esconder(); }
            else if (a == "fechar") Esconder();
        }
        catch (Exception e) { Log.Escrever("message " + texto + ": " + e); }
    }

    // --teste <folder>: waits for the mouse to answer and takes a picture of the window
    async void Foto()
    {
        EnviarLista();
        await System.Threading.Tasks.Task.Delay(9000);
        Enviar(); await System.Threading.Tasks.Task.Delay(1500);
        using (var f = File.Create(Path.Combine(teste, "mouse.png")))
            await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
        Application.Exit();
    }

    /* opening and closing */
    public void Abrir()
    {
        if (!pronto) { AbrirAoIniciar = true; CarregarTela(3); return; } // still starting: opens as soon as it is ready
        if (Visible) return;
        escolhido = null; Enviar();
        Mostrar(); Nativo.PegarFoco(Handle); web.Focus();
    }
    public void AbrirPeloAtalho() { BeginInvoke((Action)Abrir); }
    int Escala(int px) { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return (int)(px * g.DpiX / 96f); }
    void Posicionar()
    {
        var a = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(a.Right - Width - Escala(12), a.Bottom - Height - Escala(12));
    }

    // moves the window frame by frame, in step with the display, passing behind the taskbar
    void Deslizar(int de, int ate, int ms, bool freando)
    {
        IntPtr barra = Nativo.FindWindow("Shell_TrayWnd", null);
        var t = Stopwatch.StartNew(); double x = 0;
        while (x < 1)
        {
            x = Math.Min(1, t.Elapsed.TotalMilliseconds / ms);
            double r = freando ? 1 - Math.Pow(1 - x, 4) : x * x * x;
            Nativo.SetWindowPos(Handle, barra, Left, de + (int)Math.Round((ate - de) * r), 0, 0, 0x0011); // without resizing or stealing focus
            Nativo.DwmFlush();
        }
    }
    int ForaDaTela { get { return Screen.PrimaryScreen.Bounds.Bottom; } }

    void Mostrar()
    {
        if (teste == null) Atualizacao.AoAbrir(() => BeginInvoke((Action)Enviar));
        if (animando) return; animando = true;
        Posicionar(); int fim = Top; Top = ForaDaTela;
        if (pronto) web.CoreWebView2.PostWebMessageAsJson("{\"abrir\":true}");
        Show(); int redondo = 2; Nativo.DwmSetWindowAttribute(Handle, 33, ref redondo, 4); Activate(); web.Focus();
        Deslizar(ForaDaTela, fim, 300, true);
        TopMost = true; animando = false; Enviar();
    }

    void Esconder()
    {
        if (!Visible || animando) return; animando = true;
        Deslizar(Top, ForaDaTela, 170, false);
        Hide(); animando = false; escondidoEm = DateTime.Now;
    }

}

static class Programa
{
    [STAThread]
    static void Main(string[] args)
    {
        int esperar = Array.IndexOf(args, "--esperar");
        if (esperar >= 0) try { Process.GetProcessById(int.Parse(args[esperar + 1])).WaitForExit(15000); } catch (ArgumentException) { } // already closed
        bool mostrar = Array.IndexOf(args, "--open") >= 0, fotografar = args.Length > 1 && args[0] == "--teste";
        Tarefa.Ler();
        // with Mouse without Borders, the task opens the program as administrator
        if (Tarefa.Existe && !Tarefa.Admin && !fotografar && Array.IndexOf(args, "--tarefa") < 0 && !Aberto() && Tarefa.Rodar())
        {
            for (int i = 0; mostrar && i < 100; i++)
            {
                EventWaitHandle pronto;
                if (EventWaitHandle.TryOpenExisting("SimpleMouseControlAbrir", out pronto)) { pronto.Set(); break; }
                Thread.Sleep(100);
            }
            return;
        }
        bool primeiro;
        using (var trava = new Mutex(true, "SimpleMouseControl", out primeiro))
        {
            // opening it again (shortcut) shows the window of the instance already running
            var abrir = new EventWaitHandle(false, EventResetMode.AutoReset, "SimpleMouseControlAbrir");
            if (!primeiro) { abrir.Set(); return; }
            Nativo.SetProcessDPIAware();
            // as administrator, Windows would block the notice that the taskbar is ready (sign-in, Explorer restarted) and the tray icon would be missing
            if (Tarefa.Admin && !Nativo.ChangeWindowMessageFilter(Nativo.RegisterWindowMessage("TaskbarCreated"), 1)) Log.Escrever("tray: taskbar notice not allowed, error " + Marshal.GetLastWin32Error());
            Application.EnableVisualStyles();
            string teste = fotografar ? args[1] : null;
            var j = new Janela(teste) { AbrirAoIniciar = mostrar };
            j.Show();
            if (teste == null)
            {
                var ouvir = new Thread(() => { while (true) { abrir.WaitOne(); j.AbrirPeloAtalho(); } });
                ouvir.IsBackground = true; ouvir.Start();
                // the installer asks it to close: without administrator it couldn't end a program that has it
                var fechar = new EventWaitHandle(false, EventResetMode.AutoReset, "SimpleMouseControlSair");
                var sair = new Thread(() => { fechar.WaitOne(); j.BeginInvoke((Action)j.Sair); });
                sair.IsBackground = true; sair.Start();
            }
            Application.Run(new ApplicationContext());
        }
    }
    static bool Aberto()
    {
        Mutex m;
        if (!Mutex.TryOpenExisting("SimpleMouseControl", out m)) return false;
        m.Dispose(); return true;
    }
}
