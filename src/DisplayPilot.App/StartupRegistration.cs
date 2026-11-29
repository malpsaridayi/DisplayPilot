using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DisplayPilot.App;

/// <summary>
/// "Windows ile başlat": oturum açılır açılmaz çalışan bir zamanlanmış görev (yönetici izni gerekmez). Windows, Başlangıç klasöründeki
/// uygulamaları disk sakinleşene kadar bekleterek genellikle bir dakika kadar geç başlatır; görev ise girişte hemen çalışır.
/// Görev oluşturulamazsa eski yönteme (Başlangıç klasörü kısayolu) dönülür.
/// </summary>
internal static class StartupRegistration
{
    internal const string TaskName = "DisplayPilot Auto Start";

    private static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DisplayPilot Auto Start.lnk");

    /// <summary>Başlatmayı açar (görev, olmazsa kısayol) veya kapatır (ikisini de siler).</summary>
    internal static void Set(bool enabled)
    {
        if (enabled)
        {
            if (TryCreateTask()) DeleteShortcut();
            else CreateShortcut();
        }
        else
        {
            DeleteTask();
            DeleteShortcut();
        }
        // Eski "Run" kaydı varsa kaldırılır; oturum başına tek örnek başlasın.
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        key?.DeleteValue("DisplayPilot", throwOnMissingValue: false);
    }

    /// <summary>
    /// "Windows ile başlat" açıksa kaydın var ve çalışır olduğundan emin olur (güncelleme/taşıma sonrası kaybolmuş olabilir).
    /// Kurulu kopya kaydı kendi yoluna çevirir; geliştirme/taşınabilir kopya yalnızca kayıt eksik ya da bozuksa dokunur.
    /// Yeni görev varken eski kısayol silinir. Değişiklik yapıldıysa true döner.
    /// </summary>
    internal static bool Ensure(bool installedCopy)
    {
        string? taskTarget = TaskCommand();
        string? target = taskTarget ?? ShortcutTarget();
        bool broken = string.IsNullOrEmpty(target) || !File.Exists(target);
        bool otherPath = installedCopy && !string.Equals(target, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        // Kısayol yönteminde kalındıysa (görev yok) görev bir kez daha denenir.
        bool upgrade = installedCopy && taskTarget is null && !broken && !otherPath && TryCreateTask();
        if (upgrade) { DeleteShortcut(); return true; }
        if (!broken && !otherPath)
        {
            if (taskTarget is not null && File.Exists(ShortcutPath)) DeleteShortcut();
            return false;
        }
        Set(true);
        return true;
    }

    // ---- Zamanlanmış görev ----

    private static bool TryCreateTask()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Uygulama yolu bulunamadı.");
        string user = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName)!;
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
            "  <RegistrationInfo><Description>DisplayPilot tepside başlat</Description></RegistrationInfo>\n" +
            $"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger></Triggers>\n" +
            $"  <Principals><Principal id=\"Author\"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n" +
            "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
            "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>" +
            "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>\n" +
            $"  <Actions Context=\"Author\"><Exec><Command>{SecurityElement.Escape("\"" + exe + "\"")}</Command><Arguments>--startup</Arguments>" +
            $"<WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe) ?? "")}</WorkingDirectory></Exec></Actions>\n" +
            "</Task>\n";
        string file = Path.Combine(Path.GetTempPath(), "DisplayPilot-task-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            return RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F").ExitCode == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            LocalEventLog.Write("startup-task-error", ex.GetType().Name + ": " + ex.Message);
            return false;
        }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    private static void DeleteTask()
    {
        try { RunSchtasks($"/Delete /TN \"{TaskName}\" /F"); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* görev yok */ }
    }

    /// <summary>Görevin çalıştırdığı exe yolu; görev yoksa null.</summary>
    private static string? TaskCommand()
    {
        try
        {
            var (code, output) = RunSchtasks($"/Query /TN \"{TaskName}\" /XML");
            if (code != 0) return null;
            var m = Regex.Match(output, @"<Command>\s*(.*?)\s*</Command>", RegexOptions.Singleline);
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim('"') : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static (int ExitCode, string Output) RunSchtasks(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        }) ?? throw new InvalidOperationException("schtasks başlatılamadı.");
        string output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit(15000);
        return (process.HasExited ? process.ExitCode : -1, output);
    }

    // ---- Eski yöntem: Başlangıç klasörü kısayolu ----

    private static string? ShortcutTarget()
    {
        if (!File.Exists(ShortcutPath)) return null;
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return null;
        object shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic shortcut = shellType.InvokeMember("CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod, null, shell, [ShortcutPath])!;
            try { return shortcut.TargetPath as string; }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    private static void CreateShortcut()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        Directory.CreateDirectory(folder);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Başlangıç kısayolu oluşturulamıyor.");
        object shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic shortcut = shellType.InvokeMember("CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod, null, shell, [ShortcutPath])!;
            try
            {
                shortcut.TargetPath = Environment.ProcessPath ?? throw new InvalidOperationException("Uygulama yolu bulunamadı.");
                shortcut.Arguments = "--startup";
                shortcut.WorkingDirectory = AppContext.BaseDirectory;
                shortcut.Description = "DisplayPilot tepside başlat";
                shortcut.Save();
            }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    private static void DeleteShortcut()
    {
        try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
