// ZeroIDE-MCP-Setup.exe: the file people download.
//
// It is this small program with the release package (zeroide-mcp.zip, byte for byte) attached behind it.
// Started, it checks the package against its SHA-256, unpacks it into %LOCALAPPDATA%\ZeroIDE-Setup and starts
// ZeroIDE-MCP.exe from there: that exe, started from an unpacked package, is the setup wizard. When the wizard
// closes, the unpacked package is removed.
//
//   ZeroIDE-MCP-Setup.exe                      unpack, open the setup wizard, clean up afterwards
//   ZeroIDE-MCP-Setup.exe /extract <folder>    only unpack the package into a new or empty folder; no windows
//   ZeroIDE-MCP-Setup.exe /quiet               as the first, but a problem is told by the exit code alone, without a message
//
// The program targets .NET Framework 4.6.2, a part of Windows 10 (since 1607) and Windows 11, so nothing has to be
// installed before it runs. It needs no administrator rights and never goes online.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ZeroIDE.Setup
{
    internal static class ExitCode
    {
        public const int Ok = 0;
        public const int NoPackage = 2;     // nothing is attached to this file
        public const int Damaged = 3;       // the package does not match its checksum
        public const int CannotUnpack = 4;  // the folder could not be prepared or written
        public const int CannotStart = 5;   // the setup wizard is missing from the package or did not start
        public const int Usage = 64;
    }

    /// <summary>The package behind the program. setup\build-setup.ps1 writes it; both sides must agree on this layout.</summary>
    internal sealed class AttachedPackage
    {
        // [the program][Magic 16][format 4][length 8][SHA-256 32][the zip]
        public const string Magic = "ZEROIDE-SETUP-1\n";
        public const int HeaderSize = 16 + 4 + 8 + 32;

        public long Offset, Length;
        public byte[] Sha256;

        /// <summary>Where the program itself ends: the end of the last section of the executable.
        /// A signature added to the file later sits after the package and does not move this point.</summary>
        public static long EndOfProgram(Stream file)
        {
            var reader = new BinaryReader(file, Encoding.ASCII, true);
            file.Position = 0x3C;
            int pe = reader.ReadInt32();
            file.Position = pe;
            if (reader.ReadUInt32() != 0x00004550) throw new InvalidDataException("not an executable");
            file.Position = pe + 6;
            int sections = reader.ReadUInt16();
            file.Position = pe + 20;
            int optionalHeader = reader.ReadUInt16();
            long table = pe + 24 + optionalHeader, end = 0;
            for (int i = 0; i < sections; i++)
            {
                file.Position = table + i * 40 + 16;
                uint size = reader.ReadUInt32(), start = reader.ReadUInt32();
                if (size > 0) end = Math.Max(end, (long)start + size);
            }
            return end;
        }

        public static AttachedPackage Find(Stream file)
        {
            try
            {
                long at = EndOfProgram(file);
                if (at <= 0 || at + HeaderSize > file.Length) return null;
                var reader = new BinaryReader(file, Encoding.ASCII, true);
                file.Position = at;
                if (Encoding.ASCII.GetString(reader.ReadBytes(16)) != Magic) return null;
                if (reader.ReadInt32() != 1) return null;
                var found = new AttachedPackage { Length = reader.ReadInt64(), Sha256 = reader.ReadBytes(32), Offset = at + HeaderSize };
                return found.Length > 0 && found.Offset + found.Length <= file.Length ? found : null;
            }
            catch (IOException) { return null; }
        }

        public Stream Open(Stream file) { return new Window(file, Offset, Length); }

        public bool Matches(Stream file)
        {
            using (var sha = SHA256.Create())
            using (var window = Open(file))
                return sha.ComputeHash(window).SequenceEqual(Sha256);
        }
    }

    /// <summary>A part of a file as a stream of its own, so the zip reader sees only the zip.</summary>
    internal sealed class Window : Stream
    {
        private readonly Stream _file;
        private readonly long _start, _length;
        private long _position;

        public Window(Stream file, long start, long length) { _file = file; _start = start; _length = length; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _length; } }
        public override long Position { get { return _position; } set { _position = value; } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            long left = _length - _position;
            if (left <= 0) return 0;
            if (count > left) count = (int)left;
            _file.Position = _start + _position;
            int read = _file.Read(buffer, offset, count);
            _position += read;
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            long to = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? _position + offset : _length + offset;
            if (to < 0) throw new IOException("before the start of the package");
            return _position = to;
        }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    internal sealed class SetupException : Exception
    {
        public readonly int Code;
        public SetupException(int code, string message) : base(message) { Code = code; }
    }

    internal static class Unpacker
    {
        public const string WizardExe = "ZeroIDE-MCP.exe";
        /// <summary>Written into the folder this program unpacks: the folder is ours and may be removed.</summary>
        public const string Marker = ".zeroide-setup";
        /// <summary>Written by the wizard when the owner hands the package to an agent: leave the folder alone.</summary>
        public const string Keep = ".keep";

        /// <summary>The folder next to the installation folder. ZEROIDE_INSTALL_ROOT moves both (tests and development).</summary>
        public static string SetupDir
        {
            get
            {
                string moved = Environment.GetEnvironmentVariable("ZEROIDE_INSTALL_ROOT");
                string root = !string.IsNullOrEmpty(moved) && Path.IsPathRooted(moved) ? moved : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(root, "ZeroIDE-Setup");
            }
        }

        /// <summary>The release zip holds one folder, zeroide-mcp\, so that "Extract all" stays tidy. Here it is dropped.</summary>
        private static string CommonTopFolder(List<string> names)
        {
            string top = null;
            foreach (string name in names)
            {
                int slash = name.IndexOf('/');
                if (slash <= 0) return "";
                string first = name.Substring(0, slash + 1);
                if (top == null) top = first; else if (top != first) return "";
            }
            return top ?? "";
        }

        public static void Unpack(Stream zipStream, string folder, Action<double> progress)
        {
            string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Read, true))
            {
                var entries = zip.Entries.Select(entry => new KeyValuePair<string, ZipArchiveEntry>(entry.FullName.Replace('\\', '/').TrimStart('/'), entry)).Where(pair => pair.Key.Length > 0).ToList();
                string top = CommonTopFolder(entries.Select(pair => pair.Key).ToList());
                long total = Math.Max(1, entries.Sum(pair => pair.Value.Length)), done = 0;
                var buffer = new byte[1 << 16];
                foreach (var pair in entries)
                {
                    string name = pair.Key.Substring(top.Length);
                    if (name.Length == 0) continue;
                    string target = Path.GetFullPath(Path.Combine(root, name.Replace('/', '\\')));
                    // A path that climbs out of the folder is not something a release package contains.
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new SetupException(ExitCode.Damaged, "The package holds a path outside its folder: " + pair.Key);
                    if (name.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var from = pair.Value.Open())
                    using (var to = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length))
                    {
                        int read;
                        while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            to.Write(buffer, 0, read);
                            done += read;
                            if (progress != null) progress(Math.Min(1.0, (double)done / total));
                        }
                    }
                    try { File.SetLastWriteTimeUtc(target, pair.Value.LastWriteTime.UtcDateTime); } catch (Exception) { /* the time is a nicety */ }
                }
            }
        }

        private static bool Retry(int times, Action action)
        {
            for (int i = 0; ; i++)
            {
                try { action(); return true; }
                catch (Exception) { if (i >= times) return false; Thread.Sleep(250); }
            }
        }

        /// <summary>An empty folder of our own. An earlier one is removed; a folder somebody else made is never touched.</summary>
        public static void PrepareFolder(string folder)
        {
            foreach (string old in new[] { folder, folder + ".old" })
            {
                if (!Directory.Exists(old)) continue;
                bool ours = File.Exists(Path.Combine(old, Marker)) || !Directory.EnumerateFileSystemEntries(old).Any();
                if (!ours) throw new SetupException(ExitCode.CannotUnpack, Words.ForeignFolder(old));
                if (!Retry(12, () => Directory.Delete(old, true))) throw new SetupException(ExitCode.CannotUnpack, Words.BusyFolder(old));
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, Marker), "Unpacked by ZeroIDE-MCP-Setup.exe on " + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture) + ". The folder is removed when the setup wizard closes.\r\n");
        }

        /// <summary>Removes the unpacked package once nobody uses it. A folder that is still in use (an installation
        /// the owner closed half-way keeps running from it) cannot be renamed, and then it is left for the next start.</summary>
        public static void Remove(string folder)
        {
            if (!File.Exists(Path.Combine(folder, Marker)) || File.Exists(Path.Combine(folder, Keep))) return;
            string gone = folder + ".old";
            if (Directory.Exists(gone) && !Retry(4, () => Directory.Delete(gone, true))) return;
            if (!Retry(40, () => Directory.Move(folder, gone))) return;
            Retry(20, () => Directory.Delete(gone, true));
        }
    }

    internal static class Words
    {
        public static bool Russian = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        private static string T(string en, string ru) { return Russian ? ru : en; }

        public const string Title = "ZeroIDE MCP Setup";
        public static string Unpacking { get { return T("Unpacking…", "Распаковываем…"); } }
        public static string Starting { get { return T("Starting the setup wizard…", "Открываем мастер установки…"); } }
        public static string Damaged { get { return T("This file is damaged or was not downloaded completely.\n\nDownload ZeroIDE-MCP-Setup.exe again from the Releases page.", "Файл повреждён или скачан не полностью.\n\nСкачай ZeroIDE-MCP-Setup.exe заново со страницы Releases."); } }
        public static string CannotUnpack(string folder, string why) { return T("Could not unpack the setup files into\n" + folder + "\n\n" + why, "Не удалось распаковать файлы установки в\n" + folder + "\n\n" + why); }
        public static string CannotStart(string why) { return T("Could not start the setup wizard.\n\n" + why, "Не удалось открыть мастер установки.\n\n" + why); }
        public static string BusyFolder(string folder) { return T("The folder is in use: " + folder + "\n\nClose the ZeroIDE MCP setup window, or wait until the installation finishes, and start this file again.", "Папка занята: " + folder + "\n\nЗакрой окно установки ZeroIDE MCP или дождись конца установки и запусти этот файл снова."); }
        public static string ForeignFolder(string folder) { return T("The folder already exists and was not made by this program: " + folder + "\n\nMove or delete it and start this file again.", "Папка уже есть, и её создала не эта программа: " + folder + "\n\nПеренеси или удали её и запусти этот файл снова."); }
    }

    /// <summary>A small window for the seconds between the double click and the wizard.</summary>
    internal sealed class Splash : Form
    {
        private static readonly Color Back = Color.FromArgb(0x13, 0x16, 0x1C), Border = Color.FromArgb(0x2A, 0x2F, 0x3A), Track = Color.FromArgb(0x24, 0x29, 0x33);
        private static readonly Color Accent = Color.FromArgb(0x5B, 0x6C, 0xFF), Primary = Color.FromArgb(0xF2, 0xF4, 0xF7), Secondary = Color.FromArgb(0xA9, 0xB0, 0xBE);
        private readonly float _scale;
        private readonly Icon _logo;
        private double _value;
        private string _line = "";

        public Splash()
        {
            using (var g = CreateGraphics()) _scale = g.DpiX / 96f;
            Text = Words.Title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)(400 * _scale), (int)(118 * _scale));
            BackColor = Back;
            DoubleBuffered = true;
            try
            {
                using (var ico = typeof(Splash).Assembly.GetManifestResourceStream("ZeroIDE.Logo.ico")) _logo = new Icon(ico, new Size(64, 64));
                Icon = _logo;
            }
            catch (Exception) { /* a window without the logo is still a window */ }
        }

        public void Set(string line, double value)
        {
            if (line == _line && Math.Abs(value - _value) < 0.004) return;
            _line = line; _value = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = _scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var pen = new Pen(Border)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            if (_logo != null) g.DrawIcon(_logo, new Rectangle((int)(24 * s), (int)(24 * s), (int)(36 * s), (int)(36 * s)));
            using (var title = new Font("Segoe UI", 12.5f, FontStyle.Bold))
            using (var body = new Font("Segoe UI", 9.5f))
            using (var primary = new SolidBrush(Primary))
            using (var secondary = new SolidBrush(Secondary))
            {
                g.DrawString("ZeroIDE MCP", title, primary, 72 * s, 20 * s);
                g.DrawString(_line, body, secondary, 73 * s, 45 * s);
            }
            var track = new RectangleF(24 * s, 86 * s, ClientSize.Width - 48 * s, 4 * s);
            using (var brush = new SolidBrush(Track)) g.FillRectangle(brush, track);
            using (var brush = new SolidBrush(Accent)) g.FillRectangle(brush, track.X, track.Y, (float)(track.Width * Math.Max(0, Math.Min(1, _value))), track.Height);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            int extract = Array.FindIndex(args, a => a.Equals("/extract", StringComparison.OrdinalIgnoreCase) || a.Equals("--extract", StringComparison.OrdinalIgnoreCase));
            bool quiet = extract >= 0 || args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
            int lang = Array.IndexOf(args, "--lang");
            if (lang >= 0 && lang + 1 < args.Length) Words.Russian = args[lang + 1] == "ru"; // the wizard takes the same switch
            try
            {
                if (extract >= 0) return extract + 1 < args.Length ? ExtractOnly(args[extract + 1]) : ExitCode.Usage;
                return Install(args.Where(a => !a.Equals("/quiet", StringComparison.OrdinalIgnoreCase)).ToArray());
            }
            catch (SetupException problem)
            {
                if (!quiet) Say(problem.Message);
                return problem.Code;
            }
            catch (Exception problem)
            {
                if (!quiet) Say(Words.CannotUnpack(Unpacker.SetupDir, problem.Message));
                return ExitCode.CannotUnpack;
            }
        }

        private static void Say(string message) { MessageBox.Show(message, Words.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }

        private static FileStream OpenSelf()
        {
            return new FileStream(Application.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        }

        private static AttachedPackage Checked(Stream self)
        {
            var package = AttachedPackage.Find(self);
            if (package == null) throw new SetupException(ExitCode.NoPackage, Words.Damaged);
            if (!package.Matches(self)) throw new SetupException(ExitCode.Damaged, Words.Damaged);
            return package;
        }

        /// <summary>For scripts and agents: the package lands in the folder as the release zip would unpack, and nothing else happens.</summary>
        private static int ExtractOnly(string folder)
        {
            folder = Path.GetFullPath(folder);
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) return ExitCode.CannotUnpack; // never mix with what is already there
            using (var self = OpenSelf())
            {
                var package = Checked(self);
                Directory.CreateDirectory(folder);
                using (var zip = package.Open(self)) Unpacker.Unpack(zip, folder, null);
            }
            return ExitCode.Ok;
        }

        private static bool WizardIsOpen()
        {
            Mutex wizard;
            if (!Mutex.TryOpenExisting("ZeroIDE-MCP.Setup", out wizard)) return false;
            wizard.Dispose();
            return true;
        }

        private static int Install(string[] args)
        {
            bool first;
            using (new Mutex(true, "ZeroIDE-MCP.SetupProgram", out first))
            {
                // A second double click while the first one is still at work, or while a wizard is open: one is enough.
                if (!first || WizardIsOpen()) return ExitCode.Ok;

                string folder = Unpacker.SetupDir;
                Process wizard = null;
                Exception failed = null;
                string line = Words.Unpacking;
                double value = 0;
                var work = new Thread(() =>
                {
                    try
                    {
                        using (var self = OpenSelf())
                        {
                            var package = Checked(self);
                            Unpacker.PrepareFolder(folder);
                            using (var zip = package.Open(self)) Unpacker.Unpack(zip, folder, done => value = done);
                        }
                        line = Words.Starting;
                        string exe = Path.Combine(folder, Unpacker.WizardExe);
                        if (!File.Exists(exe)) throw new SetupException(ExitCode.CannotStart, Words.CannotStart(Unpacker.WizardExe));
                        try { wizard = Process.Start(new ProcessStartInfo(exe, CommandLine(args)) { UseShellExecute = false, WorkingDirectory = folder }); }
                        catch (Exception problem) { throw new SetupException(ExitCode.CannotStart, Words.CannotStart(problem.Message)); }
                        // The small window stays until the wizard has a window of its own (or is gone).
                        for (int i = 0; i < 300 && !wizard.HasExited; i++)
                        {
                            wizard.Refresh();
                            if (wizard.MainWindowHandle != IntPtr.Zero) break;
                            Thread.Sleep(100);
                        }
                    }
                    catch (Exception problem) { failed = problem; }
                }) { IsBackground = true };
                work.Start();

                // Shown only when there is something to wait for: a full package takes a few seconds.
                if (!work.Join(400))
                {
                    Application.EnableVisualStyles();
                    using (var splash = new Splash())
                    using (var timer = new System.Windows.Forms.Timer { Interval = 40 })
                    {
                        splash.Set(line, value);
                        timer.Tick += (sender, e) => { if (work.IsAlive) splash.Set(line, value); else { timer.Stop(); splash.Close(); } };
                        timer.Start();
                        Application.Run(splash);
                    }
                }
                work.Join();

                if (failed != null)
                {
                    if (!(failed is SetupException) || ((SetupException)failed).Code != ExitCode.CannotUnpack) Unpacker.Remove(folder);
                    if (failed is SetupException) throw failed;
                    throw new SetupException(ExitCode.CannotUnpack, Words.CannotUnpack(folder, failed.Message));
                }

                wizard.WaitForExit();
                int code = wizard.ExitCode;
                wizard.Dispose();
                Unpacker.Remove(folder);
                return code;
            }
        }

        /// <summary>Everything this program was started with goes to the wizard unchanged (--lang ru, for one).</summary>
        private static string CommandLine(string[] args)
        {
            var line = new StringBuilder();
            foreach (string arg in args)
            {
                if (line.Length > 0) line.Append(' ');
                if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) { line.Append(arg); continue; }
                line.Append('"');
                int slashes = 0;
                foreach (char c in arg)
                {
                    if (c == '\\') { slashes++; continue; }
                    if (c == '"') line.Append('\\', slashes * 2 + 1); else line.Append('\\', slashes);
                    slashes = 0;
                    line.Append(c);
                }
                line.Append('\\', slashes * 2).Append('"');
            }
            return line.ToString();
        }
    }
}
