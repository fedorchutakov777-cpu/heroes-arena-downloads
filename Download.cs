// Heroes Arena — public Windows downloader. Only talks to GitHub Releases.
// Build with Build.cmd and the public CLIENT.json alongside this file.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("Heroes Arena — загрузка игры")]
[assembly: AssemblyProduct("Heroes Arena")]
[assembly: AssemblyDescription("Загрузка клиента для Windows с GitHub Releases")]
[assembly: AssemblyVersion("1.0.57.0")]
[assembly: AssemblyFileVersion("1.0.57.0")]

public class Part
{
    public string name { get; set; }
    public long offset { get; set; }
    public long size { get; set; }
    public string sha256 { get; set; }
    public string[] blocks { get; set; }
}
public class Client
{
    public int build { get; set; }
    public long size { get; set; }
    public int block { get; set; }
    public string sha256 { get; set; }
    public string name { get; set; }
    public Part[] parts { get; set; }
    public long expanded { get; set; }
    public int count { get; set; }
    public string setup { get; set; }
    public string launcher { get; set; }
    public string exe { get; set; }
    public string Page { get { return "https://github.com/fedorchutakov777-cpu/heroes-arena-downloads/releases/tag/v" + build; } }
    public string Url(Part part) { return Page.Replace("/tag/", "/download/") + "/" + Uri.EscapeDataString(part.name); }

    public static Client Read()
    {
        using (var s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("CLIENT.json")))
        {
            var c = new JavaScriptSerializer().Deserialize<Client>(s.ReadToEnd());
            if (c.name != "HeroesArena-" + c.build + "-Win64-Full.zip" || c.block != 8388608 ||
                c.sha256.Length != 64 || c.size <= 0 || c.expanded <= 0 || c.parts.Length != 3)
                throw new InvalidDataException("Проверьте версию загрузчика.");
            long next = 0;
            for (int i = 0; i < c.parts.Length; i++)
            {
                Part p = c.parts[i];
                if (p.name != c.name + "." + (i + 1).ToString("000", CultureInfo.InvariantCulture)
                    || p.offset != next || p.size < 1 || p.size >= 2147483648L
                    || p.blocks.Length != (p.size + c.block - 1) / c.block)
                    throw new InvalidDataException("Ошибка списка частей.");
                next += p.size;
            }
            if (next != c.size) throw new InvalidDataException("Ошибка размера архива.");
            return c;
        }
    }
}

public class Transfer
{
    public readonly Client C;
    public readonly string Dir, Zip, Partial;
    public volatile string Phase = "Подготовка";
    public long Progress, Total, Received;
    readonly object gate = new object();
    readonly CancellationToken stop;
    readonly byte[] marker;
    public Transfer(Client client, string path, CancellationToken token)
    {
        C = client;
        Dir = Path.GetFullPath(path);
        Zip = Path.Combine(Dir, C.name);
        Partial = Zip + "." + C.sha256.Substring(0, 12) + ".part";
        marker = Encoding.ASCII.GetBytes("HeroesArena/1 " + C.sha256);
        stop = token;
    }

    void Begin(string text, long length)
    {
        Interlocked.Exchange(ref Progress, 0);
        Interlocked.Exchange(ref Total, length);
        Phase = text;
    }
    static string Hex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
    static void CheckSpace(string path, long amount)
    {
        var drive = new DriveInfo(Path.GetPathRoot(path));
        if (drive.DriveFormat == "FAT32" || drive.DriveFormat == "FAT")
            throw new IOException("Для архива больше 4 ГБ выберите диск NTFS или exFAT.");
        if (drive.AvailableFreeSpace < amount + 64 * 1024 * 1024)
            throw new IOException("Мало места. Освободите " + Math.Ceiling((amount + 67108864) / 1e9) + " ГБ или выберите другой диск.");
    }
    // Preserve the Internet security zone for downloads on Windows volumes with streams.
    [DllImport("kernel32.dll", EntryPoint="CreateFileW", ExactSpelling=true, CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle OpenStream(string path, uint access, int share, IntPtr security, int mode, int attr, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint action, IntPtr input, uint sizeIn,
        IntPtr output, uint sizeOut, out uint returned, IntPtr overlapped);
    static void PrepareFile(FileStream file)
    {
        // Avoid writing 5 GB of zeros before starting the first transfer on NTFS.
        // This is a new download only. On volumes without sparse support use normal allocation.
        if (new DriveInfo(Path.GetPathRoot(file.Name)).DriveFormat != "NTFS") return;
        const uint FSCTL_SET_SPARSE = 0x900c4;
        uint returned;
        DeviceIoControl(file.SafeFileHandle, FSCTL_SET_SPARSE, IntPtr.Zero, 0,
            IntPtr.Zero, 0, out returned, IntPtr.Zero);
    }
    void InternetZone(string path)
    {
        if (new DriveInfo(Path.GetPathRoot(path)).DriveFormat != "NTFS") return;
        using (var h = OpenStream(path + ":Zone.Identifier", 0x40000000, 1, IntPtr.Zero, 2, 0, IntPtr.Zero))
        {
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 80 || err == 183) return;
                throw new IOException("Не удалось сохранить метку загрузки Windows. Код " + err);
            }
            using (var s = new FileStream(h, FileAccess.Write))
            {
                byte[] b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=" + C.Page + "\r\n");
                s.Write(b, 0, b.Length);
            }
        }
    }
    static void ReadAll(Stream s, byte[] b, int n, CancellationToken token)
    {
        for (int i = 0; i < n; )
        {
            token.ThrowIfCancellationRequested();
            int k = s.Read(b, i, Math.Min(131072, n-i));
            if (k == 0) throw new EndOfStreamException("Соединение прервано.");
            i += k;
        }
    }
    void VerifyStream(FileStream s)
    {
        Begin("Проверка SHA-256", C.size);
        if (s.Length != C.size && !(s.Name == Partial && s.Length == C.size + marker.Length))
            throw new InvalidDataException("Другой размер ZIP. Сохраните файл отдельно или выберите пустую папку.");
        s.Position = 0;
        using (var hash = SHA256.Create())
        {
            byte[] buf = new byte[1024 * 1024];
            for (long left = C.size; left > 0; )
            {
                int n = (int)Math.Min(buf.Length, left);
                ReadAll(s, buf, n, stop);
                hash.TransformBlock(buf, 0, n, buf, 0);
                Interlocked.Add(ref Progress, n);
                left -= n;
            }
            hash.TransformFinalBlock(buf, 0, 0);
            if (Hex(hash.Hash) != C.sha256)
                throw new InvalidDataException("Контрольная сумма ZIP не совпала. Сохраните старый ZIP отдельно и повторите загрузку.");
        }
    }
    public void Verify()
    {
        using (var s = new FileStream(Zip, FileMode.Open, FileAccess.Read, FileShare.Read))
            VerifyStream(s);
    }

    int Length(Part p, int i) { return (int)Math.Min(p.size - (long)i * C.block, C.block); }
    bool[][] Inspect(FileStream file)
    {
        Begin("Проверка сохранённых блоков", C.size);
        bool[][] ok = new bool[C.parts.Length][];
        byte[] b = new byte[C.block];
        using (var hash = SHA256.Create())
        {
            for (int j=0; j<C.parts.Length; j++)
            {
                Part p = C.parts[j];
                file.Position = p.offset;
                ok[j] = new bool[p.blocks.Length];
                for (int i=0; i<p.blocks.Length; i++)
                {
                    int n = Length(p,i);
                    ReadAll(file,b,n,stop);
                    ok[j][i] = Hex(hash.ComputeHash(b,0,n)) == p.blocks[i];
                    Interlocked.Add(ref Progress,n);
                }
            }
        }
        return ok;
    }
    static bool Trusted(Uri uri)
    {
        if (uri == null || uri.Scheme != "https" || !uri.IsDefaultPort || !String.IsNullOrEmpty(uri.UserInfo)) return false;
        string host = uri.DnsSafeHost.ToLowerInvariant();
        return host == "github.com" || host == "release-assets.githubusercontent.com"
            || host == "objects.githubusercontent.com" || host == "github-releases.githubusercontent.com";
    }

    // One HTTPS stream per asset. Check every redirect and use fresh links on retry.
    void ReadRange(Part part, int start, int end, bool[] ok, FileStream dest, byte[] buf, CancellationToken token)
    {
        long from = (long)start * C.block;
        long to = Math.Min((long)end * C.block, part.size) - 1;
        Uri uri = new Uri(C.Url(part));
        for (int hop = 0; hop < 6; hop++)
        {
            token.ThrowIfCancellationRequested();
            if (!Trusted(uri)) throw new InvalidDataException("Ссылка ведёт за пределы GitHub.");
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect = false;
            req.Timeout = 35000;
            req.ReadWriteTimeout = 35000;
            req.UserAgent = "HeroesArena-Windows/" + C.build;
            req.AutomaticDecompression = DecompressionMethods.None;
            req.Headers[HttpRequestHeader.AcceptEncoding] = "identity";
            bool partial = from != 0 || to + 1 != part.size;
            if (partial) req.AddRange(from, to);
            using (token.Register(req.Abort))
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                int status = (int)response.StatusCode;
                if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308)
                {
                    uri = new Uri(uri, response.Headers[HttpResponseHeader.Location]);
                    continue;
                }
                bool full = status == 200;
                long want = full ? part.size : to - from + 1;
                string range = String.Format(CultureInfo.InvariantCulture, "bytes {0}-{1}/{2}", from, to, part.size);
                if (!(full || (status == 206 && range == response.Headers[HttpResponseHeader.ContentRange])) ||
                    (response.ContentLength != -1 && response.ContentLength != want))
                    throw new InvalidDataException("GitHub вернул неверный диапазон.");
                using (var body = response.GetResponseStream())
                using (var hash = SHA256.Create())
                {
                    // A proxy that ignores Range can still serve the entire part.
                    for (int i = full ? 0 : start; i < (full ? ok.Length : end); i++)
                    {
                        int n = Length(part, i);
                        ReadAll(body, buf, n, token);
                        Interlocked.Add(ref Received, n);
                        if (ok[i]) continue;
                        if (Hex(hash.ComputeHash(buf,0,n)) != part.blocks[i])
                            throw new InvalidDataException("Повреждён блок " + (i+1) + " в " + part.name);
                        lock (gate)
                        {
                            dest.Position = part.offset + (long)i * C.block;
                            dest.Write(buf,0,n);
                        }
                        ok[i] = true;
                        Interlocked.Add(ref Progress, n);
                    }
                }
                return;
            }
        }
        throw new WebException("Слишком много перенаправлений.");
    }
    void FetchPart(Part part, bool[] ok, FileStream dest, CancellationToken token)
    {
        byte[] buf = new byte[C.block];
        int mistakes = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int start = Array.IndexOf(ok, false);
            if (start < 0) return;
            int end = start+1;
            while (end < ok.Length && !ok[end]) end++;
            try
            {
                ReadRange(part, start, end, ok, dest, buf, token);
                mistakes=0;
            }
            catch (Exception ex)
            {
                WebException net = ex as WebException;
                if (net != null && net.Response != null) net.Response.Close();
                token.ThrowIfCancellationRequested();
                if (net == null && !(ex is IOException || ex is InvalidDataException)) throw;
                if (ok[start]) mistakes = 0;
                if (++mistakes > 5)
                    throw new IOException("Сбой при загрузке " + part.name + ". " + ex.Message + " Можно продолжить позже.", ex);
                if (token.WaitHandle.WaitOne(1000 * (1 << (mistakes - 1)))) token.ThrowIfCancellationRequested();
            }
        }
    }

    public void Fetch()
    {
        Directory.CreateDirectory(Dir);
        if (File.Exists(Zip)) { Verify(); return; }
        bool fresh = !File.Exists(Partial);
        if (fresh) CheckSpace(Dir,C.size);
        else if ((File.GetAttributes(Partial) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Выберите другую папку для загрузки.");
        using (var file = new FileStream(Partial, fresh ? FileMode.CreateNew : FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bool complete = !fresh && file.Length == C.size;
            if (!complete)
            {
                if (fresh)
                {
                    Begin("Подготовка места на диске", C.size);
                    PrepareFile(file);
                    file.SetLength(C.size + marker.Length);
                    file.Position = C.size;
                    file.Write(marker,0,marker.Length);
                    file.Flush(true);
                }
                else
                {
                    byte[] tail = new byte[marker.Length];
                    if (file.Length == C.size + marker.Length)
                    {
                        file.Position = C.size;
                        ReadAll(file, tail, tail.Length, stop);
                    }
                    if (Hex(tail) != Hex(marker)) throw new IOException("Имя временного файла занято. Выберите другую папку.");
                }
                var marks = fresh ? Array.ConvertAll(C.parts, p => new bool[p.blocks.Length]) : Inspect(file);
                Begin("Загрузка с GitHub", C.size);
                for (int i = 0; i < marks.Length; i++)
                    for (int j = 0; j < marks[i].Length; j++)
                        if (marks[i][j]) Interlocked.Add(ref Progress, Length(C.parts[i],j));
                if (!fresh && (File.GetAttributes(Partial) & FileAttributes.SparseFile) != 0 && Progress < C.size)
                    CheckSpace(Dir, C.size - Progress);
                using (var group = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    Exception error = null;
                    Task[] workers = new Task[C.parts.Length];
                    for (int i=0; i<workers.Length; i++)
                    {
                        int k = i;
                        workers[i] = Task.Run(() =>
                        {
                            try { FetchPart(C.parts[k],marks[k],file,group.Token); }
                            catch (Exception ex)
                            {
                                Interlocked.CompareExchange(ref error, ex, null);
                                group.Cancel();
                            }
                        });
                    }
                    Task.WaitAll(workers);
                    stop.ThrowIfCancellationRequested();
                    if (error != null) throw error;
                }
                file.Flush(true);
            }
            VerifyStream(file);
            stop.ThrowIfCancellationRequested();
            if (!complete) { file.SetLength(C.size); file.Flush(true); }
        }
        InternetZone(Partial);
        File.Move(Partial, Zip);
    }
}

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 12;
            Client c = Client.Read();
            if (args.Length != 0)
            {
                if (args.Length != 2) return 2;
                Transfer job = new Transfer(c, args[1], CancellationToken.None);
                switch (args[0])
                {
                    case "--fetch": job.Fetch(); break;
                    case "--verify": job.Verify(); break;
                    default: return 2;
                }
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Window(c));
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 0) MessageBox.Show(ex.Message, "Heroes Arena", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
public sealed class Window : Form
{
    readonly Client client;
    readonly Color light = Color.FromArgb(230,239,243), gold = Color.FromArgb(244,208,147);
    readonly Color grey = Color.FromArgb(161,187,203), teal = Color.FromArgb(108,217,199);
    readonly Color ink = Color.FromArgb(9,21,34), panel = Color.FromArgb(20,40,56);
    Label stage, count, detail, note, location;
    Button primary, browse, alternative, manual;
    Panel track, fill;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = new Stopwatch();
    CancellationTokenSource cancellation;
    Transfer transfer;
    string folder;
    bool verified;
    bool closing;
    double rate, last;
    long previous;

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)]Guid id, uint flags, IntPtr token, out IntPtr path);

    static string DefaultFolder()
    {
        IntPtr path;
        string root = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"),0,IntPtr.Zero,out path)==0)
        {
            root = Marshal.PtrToStringUni(path);
            Marshal.FreeCoTaskMem(path);
        }
        return Path.Combine(root,"Heroes Arena");
    }

    Label TextAt(string text,int x,int y,int w,int h,float size,Color color,bool bold)
    {
        var label = new Label { Text=text, AutoSize=false, UseMnemonic=false, AutoEllipsis=true,
            TextAlign=ContentAlignment.MiddleLeft, ForeColor=color, BackColor=ink,
            Font=new Font(bold ? "Segoe UI Semibold" : "Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel) };
        label.SetBounds(x,y,w,h);
        Controls.Add(label);
        return label;
    }

    Button ActionAt(string title,int x,int y,int w,int h,bool accent)
    {
        Button b = new Button { Text=title, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
            Font=new Font("Segoe UI Semibold",16,FontStyle.Regular,GraphicsUnit.Pixel),
            BackColor=accent?gold:panel, ForeColor=accent?ink:light };
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=accent?Color.FromArgb(255,228,175):Color.FromArgb(31,59,76);
        b.FlatAppearance.MouseDownBackColor=accent?Color.FromArgb(214,176,112):Color.FromArgb(42,72,91);
        b.SetBounds(x,y,w,h);
        b.SizeChanged += delegate { Round(b); };
        Round(b);
        Controls.Add(b);
        return b;
    }

    static void Round(Control b)
    {
        int r=18, w=b.Width-1,h=b.Height-1;
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddArc(0,0,r,r,180,90); path.AddArc(w-r,0,r,r,270,90);
            path.AddArc(w-r,h-r,r,r,0,90); path.AddArc(0,h-r,r,r,90,90);
            path.CloseFigure();
            Region old=b.Region;
            b.Region=new Region(path);
            if(old!=null) old.Dispose();
        }
    }

    public Window(Client c)
    {
        client=c;
        SuspendLayout();
        AutoScaleMode=AutoScaleMode.None;
        BackColor=ink;
        ForeColor=light;
        Text="Heroes Arena  •  Сборка " + c.build;
        ClientSize=new Size(780,530);
        FormBorderStyle=FormBorderStyle.FixedSingle;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        DoubleBuffered=true;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Aurora.jpg"))
        using (var art=Image.FromStream(stream))
            Controls.Add(new PictureBox { Image=new Bitmap(art),SizeMode=PictureBoxSizeMode.StretchImage,
                Bounds=new Rectangle(0,0,780,183) });
        TextAt("СБОРКА " + c.build + "     /     WINDOWS 10 И 11     /     64 БИТА",34,147,405,23,13,grey,true);
        stage=TextAt("Загрузка клиента",34,194,548,39,25,light,true);
        count=TextAt(Gb(c.size)+" ГБ",590,194,156,39,23,teal,true);
        count.TextAlign=ContentAlignment.MiddleRight;
        track=new Panel { BackColor=Color.FromArgb(35,58,70), Bounds=new Rectangle(37,247,706,7) };
        fill=new Panel { BackColor=teal, Bounds=new Rectangle(0,0,0,7) };
        track.Controls.Add(fill); Controls.Add(track);
        detail=TextAt("",34,264,712,28,16,grey,false);
        TextAt("ПАПКА ДЛЯ ИГРЫ",34,310,496,23,13,gold,true);
        location=TextAt("",35,337,565,39,16,light,false);
        location.BackColor=panel;location.Padding=new Padding(9,0,9,0);
        browse=ActionAt("Изменить",613,336,132,42,false);
        primary=ActionAt("Скачать",36,399,245,52,true);
        alternative=ActionAt("Открыть папку",297,399,207,52,false);
        manual=ActionAt("Скачать вручную  ↗",528,399,217,52,false);
        note=TextAt("",34,464,715,51,15,grey,false);
        folder=DefaultFolder();
        ResetView();
        AcceptButton=primary;
        primary.TabIndex=0;
        primary.Click += delegate {
            if(cancellation!=null)
            {
                primary.Enabled=false;
                primary.Text="Остановка…";
                cancellation.Cancel();
            }
            else if(verified) Unpack();
            else RunJob();
        };
        browse.Click += delegate {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description="Выберите папку для архива и игры";
                dialog.SelectedPath=Directory.Exists(folder)?folder:Path.GetDirectoryName(folder);
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                folder=dialog.SelectedPath;
                ResetView();
            }
        };
        alternative.Click += delegate { ShowFiles(); };
        manual.Click += delegate {
            try { Process.Start(new ProcessStartInfo(c.Page) { UseShellExecute=true }); }
            catch(Exception) { MessageBox.Show(this,c.Page,"Адрес для скачивания"); }
        };
        timer.Interval=350;
        timer.Tick += delegate { UpdateScreen(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if(cancellation!=null && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true; closing=true; primary.Enabled=false; cancellation.Cancel();
            }
        };
        ResumeLayout(false);
    }

    static string Gb(long n) { return (n/1e9).ToString("0.00", CultureInfo.GetCultureInfo("ru-RU")); }

    void ResetView()
    {
        verified=false;
        transfer=null;
        location.Text=folder;
        stage.Text="Загрузка клиента";
        count.Text=Gb(client.size)+" ГБ";
        fill.Width=0;
        detail.Text="Нужно 12 ГБ для архива и игры. Загрузку можно приостановить.";
        note.Text="Для совместного матча войдите в Steam с разных аккаунтов и добавьте друг друга в друзья.";
        primary.Text="Скачать";
        alternative.Text="Открыть папку";
        try
        {
            var t=new Transfer(client,folder,CancellationToken.None);
            if(File.Exists(t.Zip)) primary.Text="Проверить ZIP";
            else if(File.Exists(t.Partial)) primary.Text="Продолжить";
            else if(new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace<12000000000L)
                detail.Text="На этом диске меньше 12 ГБ. Выберите диск с местом для архива и игры.";
        }
        catch(IOException) {}
    }
    void ShowFiles()
    {
        try
        {
            if(verified)
            {
                string focus=transfer.Zip;
                Process.Start("explorer.exe","/select,\"" + focus + "\"");
            }
            else
            {
                Directory.CreateDirectory(folder);
                Process.Start("explorer.exe","\"" + folder + "\"");
            }
        }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"Не удалось открыть папку"); }
    }
    // Ask Windows to display its normal "Extract All" wizard on explicit user action.
    // Other shell languages can use Explorer directly. No downloaded program is run.
    public static object ExtractionVerb(string zip)
    {
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
        dynamic folder=shell.NameSpace(Path.GetDirectoryName(zip));
        dynamic item=folder.ParseName(Path.GetFileName(zip));
        if(item==null) return null;
        foreach(dynamic action in item.Verbs())
        {
            string title=((string)action.Name ?? "").Replace("&","").Trim().TrimEnd('.', '…').Trim();
            if(String.Equals(title,"Извлечь все",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(title,"Извлечь всё",StringComparison.OrdinalIgnoreCase) ||
                String.Equals(title,"Extract All",StringComparison.OrdinalIgnoreCase)) return action;
        }
        return null;
    }
    void Unpack()
    {
        try
        {
            if(!File.Exists(transfer.Zip)) { ResetView(); return; }
            dynamic action=ExtractionVerb(transfer.Zip);
            if(action!=null)
            {
                action.DoIt();
                return;
            }
        }
        catch(Exception) { /* Fall back to the standard file selection below. */ }
        ShowFiles();
    }
    void UpdateScreen()
    {
        if(transfer==null) return;
        long size=Interlocked.Read(ref transfer.Total), done=Interlocked.Read(ref transfer.Progress);
        double fraction=size==0?0:Math.Min(1.0,done/(double)size);
        stage.Text=transfer.Phase;
        if(size==0 || stage.Text=="Подготовка места на диске")
        {
            detail.Text="Подготовка архива. На медленном диске это может занять около минуты.";
            count.Text=Gb(client.size)+" ГБ";
            fill.Width=0;
            return;
        }
        fill.Width=(int)(track.Width*fraction);
        count.Text=(fraction*100).ToString("0.0")+" %";
        detail.Text=Gb(done)+" из "+Gb(size)+" ГБ";
        if(transfer.Phase=="Загрузка с GitHub")
        {
            long received=Interlocked.Read(ref transfer.Received);
            double now=watch.Elapsed.TotalSeconds;
            if(now-last>=1.5)
            {
                double next=(received-previous)/(now-last);
                rate=rate<=0?next:rate*.67+next*.33;
                previous=received;
                last=now;
            }
            if(rate>0)
            {
                detail.Text+="      •      "+(rate/1e6).ToString("0.0")+" МБ/с";
                if(rate>1000 && done<size)
                {
                    var eta=TimeSpan.FromSeconds((size-done)/rate);
                    detail.Text+="      •      осталось около "+(int)eta.TotalMinutes+" мин "+eta.Seconds+" с";
                }
            }
            else detail.Text+="      •      подключение к GitHub";
        }
    }

    async void RunJob()
    {
        cancellation=new CancellationTokenSource();
        browse.Enabled=false;
        primary.Text="Пауза";
        note.Text=
            "Загрузчик проверяет каждый блок и сверяет весь архив по SHA-256.";
        try
        {
            transfer=new Transfer(client,folder,cancellation.Token);
            previous=0; last=rate=0;
            watch.Restart(); UpdateScreen(); timer.Start();
            await Task.Run(() => transfer.Fetch());
            verified=true;
            fill.Width=track.Width;
            count.Text="100 %";
            stage.Text="Архив проверен";
            detail.Text="Контрольная сумма SHA-256 совпала. Для распаковки нужно ещё 6 ГБ.";
            primary.Text="Извлечь все";
            alternative.Text="Показать ZIP";
            note.Text="В Проводнике выберите «Извлечь все». Откройте Setup-HeroesArena.exe из новой папки. Сохраните распакованную игру в этой папке.";
        }
        catch(OperationCanceledException)
        {
            stage.Text="Пауза";
            detail.Text="Чтобы продолжить, выберите ту же папку.";
            primary.Text="Продолжить";
        }
        catch(Exception ex)
        {
            timer.Stop();
            stage.Text="Загрузка остановлена";
            detail.Text="Можно повторить попытку или скачать вручную.";
            primary.Text="Повторить";
            if(!closing) MessageBox.Show(this,ex.Message,"Heroes Arena",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            timer.Stop(); watch.Stop();
            browse.Enabled=true; primary.Enabled=true;
            cancellation.Dispose(); cancellation=null;
            if(closing) Close();
        }
    }
}
