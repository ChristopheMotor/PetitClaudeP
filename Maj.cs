// Mise à jour automatique : chaque nuit, une nouvelle version du petit Claude est publiée sur GitHub.
// Quand l'ordi est allumé, il la récupère (git pull), la compile à côté, et ne la prend que si elle compile.
// Si la compilation échoue, il garde sa version actuelle et publie l'erreur (ETAT-COMPILATION.md)
// pour que l'amélioration du soir suivant la corrige.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Maj
{
    public static bool On = true;
    static int running;

    static string Dir { get { return Path.GetDirectoryName(Application.ExecutablePath); } }

    // Lance une commande et renvoie (code, sortie) ; -1 si elle ne répond pas à temps
    static int Run(string exe, string args, out string output, int timeoutMs = 120000)
    {
        output = "";
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                WorkingDirectory = Dir, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                string o = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                output = (o + "\n" + err.Result).Trim();
                return p.ExitCode;
            }
        }
        catch (Exception ex) { output = ex.Message; return -1; }
    }

    static string Git(string args) { string o; return Run("git", args, out o, 60000) == 0 ? o.Trim() : null; }

    // Vérifie s'il y a une nouvelle version ; appelle done(message) sur le fil de l'interface :
    // null = rien de nouveau, sinon un message à dire. restart = vrai si la nouvelle version est prête.
    public static void Check(Control ui, bool manual, Action<string, bool> done)
    {
        if (Interlocked.Exchange(ref running, 1) == 1) return;
        new Thread(() =>
        {
            string msg = null; bool restart = false;
            try { msg = Work(manual, out restart); }
            catch (Exception ex) { Settings.Log(ex); msg = manual ? "Je n'ai pas pu chercher de mise à jour." : null; }
            finally { Interlocked.Exchange(ref running, 0); }
            try { ui.BeginInvoke(done, msg, restart); } catch { }
        }) { IsBackground = true }.Start();
    }

    static string Work(bool manual, out bool restart)
    {
        restart = false;
        if (!Directory.Exists(Path.Combine(Dir, ".git"))) return manual ? "Je ne suis pas dans un dossier git, je ne peux pas me mettre à jour." : null;
        if (Git("fetch --quiet origin main") == null) return manual ? "Pas de connexion à GitHub pour l'instant." : null;
        string head = Git("rev-parse HEAD"), remote = Git("rev-parse origin/main");
        if (head == null || remote == null) return null;
        if (head == remote) return manual ? "Je suis déjà à jour !" : null;
        // Tes modifications locales passent avant : on ne force jamais
        if (Git("pull --ff-only --quiet origin main") == null) return manual ? "Je n'ai pas pu récupérer la nouvelle version (modifications locales ?)." : null;

        // Compile à côté, sans toucher au programme qui tourne
        string newExe = Path.Combine(Dir, "PetitClaude.nouveau.exe");
        string csc = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe";
        string wpf = @"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF";
        var files = Directory.GetFiles(Dir, "*.cs").Select(Path.GetFileName).OrderBy(f => f).ToArray();
        string args = "/nologo /target:winexe /codepage:65001 /optimize \"/out:" + newExe + "\" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll"
            + " /r:System.Web.Extensions.dll /r:System.Data.dll /r:Microsoft.VisualBasic.dll /r:Microsoft.CSharp.dll"
            + " \"/r:" + wpf + "\\UIAutomationClient.dll\" \"/r:" + wpf + "\\UIAutomationTypes.dll\" \"/r:" + wpf + "\\WindowsBase.dll\" "
            + string.Join(" ", files.Select(f => "\"" + f + "\""));
        string output;
        int code = Run(csc, args, out output, 180000);
        if (code != 0 || !File.Exists(newExe))
        {
            // Il garde sa version et laisse un mot pour la prochaine amélioration
            string errors = string.Join("\n", output.Split('\n').Where(l => l.Contains("error")).Take(40));
            File.WriteAllText(Path.Combine(Dir, "ETAT-COMPILATION.md"),
                "# La dernière version ne compile pas sur le PC Windows\n\n" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " — version " + remote.Substring(0, 7)
                + "\n\nLe petit Claude garde sa version précédente en attendant. À corriger en priorité, puis supprimer ce fichier.\n\n```\n" + errors + "\n```\n", Encoding.UTF8);
            Git("add ETAT-COMPILATION.md");
            Git("commit -q -m \"La version de la nuit ne compile pas sur Windows\"");
            Git("push -q origin main");
            return "Ma mise à jour de la nuit ne marche pas, alors je garde ma version d'hier. Elle sera réparée ce soir.";
        }
        restart = true;
        return null;
    }

    // Remplace le programme par la nouvelle version et redémarre (via un petit script, une fois qu'il est fermé)
    public static void Apply()
    {
        string exe = Application.ExecutablePath, newExe = Path.Combine(Dir, "PetitClaude.nouveau.exe");
        string cmd = Path.Combine(Path.GetTempPath(), "petitclaude-maj.cmd");
        File.WriteAllText(cmd,
            "@echo off\r\n" +
            ":attend\r\n" +
            "tasklist /fi \"pid eq " + Process.GetCurrentProcess().Id + "\" | find \"" + Process.GetCurrentProcess().Id + "\" >nul && (timeout /t 1 /nobreak >nul & goto attend)\r\n" +
            "move /y \"" + newExe + "\" \"" + exe + "\" >nul\r\n" +
            "start \"\" explorer.exe \"" + exe + "\"\r\n", Encoding.Default);
        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        // Fermeture normale ; si une fenêtre (bulle, trésor…) s'y oppose, on part quand même pour que la mise à jour se fasse
        try { Application.Exit(); } catch (Exception ex) { Settings.Log(ex); }
        Environment.Exit(0);
    }

    // La dernière ligne de AMELIORATIONS.md : ce qu'il a appris cette nuit
    public static string LastImprovement()
    {
        try
        {
            string f = Path.Combine(Dir, "AMELIORATIONS.md");
            if (!File.Exists(f)) return null;
            var line = File.ReadAllLines(f, Encoding.UTF8).Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("- ") || (l.Length > 11 && char.IsDigit(l[0])));
            if (line == null) return null;
            return System.Text.RegularExpressions.Regex.Replace(line.TrimStart('-', ' '), @"^\d{4}-\d{2}-\d{2}\s*:\s*", "");
        }
        catch { return null; }
    }
}
