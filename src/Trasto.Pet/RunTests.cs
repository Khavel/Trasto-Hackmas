using System.Diagnostics;
using Trasto.Decisions;
using Trasto.Engine;
using static Trasto.Pet.Ui;

namespace Trasto.Pet;

// This capability belongs to a local, foreground user action. No hook, website,
// mailbox, Box document or command-line argument dispatches a TestCommand.
internal sealed class TestCommand
{
    internal sealed record Outcome(int Passed,int Total,int Exit);
    readonly string project;
    readonly string host;
    internal TestCommand(string selected)
    {
        if(!Path.IsPathFullyQualified(selected) || selected.StartsWith(@"\\") ||
           selected.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
            throw new InvalidDataException();
        project=Path.GetFullPath(selected);
        Check();
        host=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
    }

    void Check()
    {
        var file=new FileInfo(project);
        if(!file.Extension.Equals(".csproj",StringComparison.OrdinalIgnoreCase) || !file.Exists ||
            new DriveInfo(Path.GetPathRoot(project)!).DriveType!=DriveType.Fixed ||
            file.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        for(var dir=file.Directory;dir!=null;dir=dir.Parent)
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
    }

    internal ProcessStartInfo Plan(string folder)
    {
        var start=new ProcessStartInfo(host){WorkingDirectory=Path.GetDirectoryName(project)!,
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in new[]{"test",project,"-c","Release","--no-build","--no-restore",
            "--logger","trx;LogFileName=run.trx","--results-directory",folder})
            start.ArgumentList.Add(arg);
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        foreach(var key in start.Environment.Keys.ToArray())
            if(key.StartsWith("TRASTO_",StringComparison.OrdinalIgnoreCase) ||
                key.EndsWith("_TOKEN",StringComparison.OrdinalIgnoreCase) ||
                key.EndsWith("_API_KEY",StringComparison.OrdinalIgnoreCase))start.Environment.Remove(key);
        return start;
    }

    internal async Task<Outcome?> Run(Func<string,bool> confirm,CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string folder=Directory.CreateTempSubdirectory("trasto-test-").FullName;
        try
        {
            var start=Plan(folder);
            var prompt="\""+host+"\" "+string.Join(" ",start.ArgumentList.Select(a=>"\""+a+"\""));
            if(!confirm(prompt))return null;
            cancel.ThrowIfCancellationRequested();
            Check();
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));
            var token=timeout.Token;
            var began=DateTimeOffset.UtcNow;
            using var child=Process.Start(start)??throw new IOException();
            using var kill=token.Register(()=>{
                try{if(!child.HasExited)child.Kill(entireProcessTree:true);}
                catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException){}
            });
            child.StandardInput.Close();
            var drain=Task.WhenAll(child.StandardError.BaseStream.CopyToAsync(Stream.Null,token),
                child.StandardOutput.BaseStream.CopyToAsync(Stream.Null,token));
            await Task.WhenAll(drain,child.WaitForExitAsync(token)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(child.ExitCode is not (0 or 1))throw new InvalidDataException();
            var report=new FileInfo(Path.Combine(folder,"run.trx"));
            if(!report.Exists || report.LinkTarget!=null || report.Length is <1 or >16*1024*1024 ||
                new DirectoryInfo(folder).LinkTarget!=null)throw new InvalidDataException();
            using var file=report.OpenRead();
            var run=TrxSample.Read(file,DateTimeOffset.UtcNow).Counts;
            if(run.Total==0 || run.Finished<began.AddSeconds(-1) || run.Finished>DateTimeOffset.UtcNow.AddSeconds(1)
                || (run.Total==run.Passed)!=(child.ExitCode==0))throw new InvalidDataException();
            return new(run.Passed,run.Total,child.ExitCode);
        }
        finally
        {
            // No recursive delete of anything a project may have created.
            try
            {
                if(new DirectoryInfo(folder).LinkTarget==null)
                {
                    File.Delete(Path.Combine(folder,"run.trx"));
                    Directory.Delete(folder,false);
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        }
    }
}

internal sealed partial class Companion
{
    CancellationTokenSource? localRun;
    string? lastRunNote;
    bool CanTest=>!offscreen && !closed && !locked && !hide.Checked && !discreet.Checked;
    void FillTestCommand(ToolStripItemCollection rows)
    {
        if(localRun is {} running)
            rows.Add(new BranchItem(Pick("Cancel test run","Cancelar pruebas"),Mark.Action,
                Pick("Local · two minute limit","Local · máximo dos minutos"),()=>{if(localRun==running)running.Cancel();}));
        else if(CanTest)
            rows.Add(new BranchItem(Pick("Run tests once…","Ejecutar pruebas…"),Mark.Action,
                lastRunNote??Pick("Choose a trusted .NET project","Elegir proyecto .NET de confianza"),()=>Post(ChooseTest)));
    }
    async void ChooseTest()
    {
        if(!CanTest || choosingRuns || localRun!=null)return;
        using var select=new OpenFileDialog{Title=Pick("Choose your own prebuilt test project","Elige tus pruebas ya compiladas"),
            Filter=".NET test project|*.csproj",CheckFileExists=true,RestoreDirectory=true,
            AddToRecent=false,DereferenceLinks=false};
        using var cancel=new CancellationTokenSource();
        localRun=cancel;
        try
        {
            if(select.ShowDialog()!=DialogResult.OK || !CanTest)return;
            var job=new TestCommand(select.FileName);
            var result=await job.Run(command=>CanTest && MessageBox.Show(
                Pick("Run once? Only choose a trusted project. Its code runs with your permissions, including file and network access. Uses existing Release binaries. Other alerts are independent.",
                "¿Ejecutar una vez? Solo proyectos de confianza. Su código tendrá tus permisos de archivos y red. Usa la compilación Release existente. Otros avisos son independientes.")
                +"\n\n"+command,"Trasto · .NET",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)
                ==DialogResult.OK && CanTest,cancel.Token);
            if(result==null)return;
            lastRunNote=Pick($"{result.Passed}/{result.Total} passed · last run",$"{result.Passed}/{result.Total} correctas · última ronda");
            if(CanTest && !PermissionShowing)Play(result.Exit==0?Scene.GoodNews:Scene.Verified,
                new("LOCAL · .NET",lastRunNote,Pick("Release · one run","Release · una ronda")));
        }
        catch(Exception ex) when(FlyLease.Expected(ex) || ex is System.Xml.XmlException)
        {
            lastRunNote=ex is OperationCanceledException?Pick("Stopped or timed out","Cancelado o agotado"):Pick("No confirmed result","Resultado sin confirmar");
            if(CanTest && !PermissionShowing)Play(Scene.Verified,new("LOCAL · .NET",lastRunNote,Pick("Check the Release build.","Revisa la compilación.")));
        }
        finally{localRun=null;}
    }
}
