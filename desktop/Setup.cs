// SPDX-License-Identifier: AGPL-3.0-or-later
#if IB_SETUP
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("InvoiceBridge für Haßfa – Setup")]
[assembly: AssemblyProduct("InvoiceBridge für Haßfa")]
[assembly: AssemblyCompany("KIG Software Solutions")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

sealed class Setup : Form
{
    const string Product = "InvoiceBridge für Haßfa";
    const string MicrosoftUrl = "https://download.visualstudio.microsoft.com/download/pr/c5d455ba-0384-409f-a5c4-c8faba4b0205/7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835/VC_redist.x64.exe";
    const string RuntimeHash = "7ACA0477C32519E54D888102ECF02495C8C05F83D61858A73BF75958DDC29835";
    const long RuntimeSize = 18863152;
    const string MsiHash = "6EF24CD157160D475D87D4032983C1CDC230D12A832FD29D51F004BA19088AAF";
    const long MsiSize = 438684798;
    static readonly Version Minimum = new Version(14,40,0,0);
    readonly Label message = new Label();
    readonly Button next = new Button(), cancel = new Button();
    readonly ProgressBar bar = new ProgressBar();
    CancellationTokenSource download;
    bool working, finished, needsRuntime;
    static readonly Color Petrol = Color.FromArgb(8,74,83);

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.Run(new Setup()); }
        catch { MessageBox.Show("Setup konnte nicht gestartet werden. Bitte Windows und das .NET Framework 4.8 prüfen.",Product); }
    }

    Setup()
    {
        Text = Product + " – Setup";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI",10);
        BackColor = Color.White;
        ForeColor = Color.FromArgb(31,52,59);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(565,343);
        var picture = new PictureBox { SizeMode=PictureBoxSizeMode.Zoom,
            Image=Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo")) };
        Place(picture,24,22,56,56);
        Place(new Label {Text=Product,Font=new Font("Segoe UI",18,FontStyle.Bold),ForeColor=Petrol},95,17,458,40);
        Place(new Label {Text="von KIG Software Solutions    ·    1.1.0",ForeColor=Petrol},98,55,442,28);
        Place(message,26,102,516,114);
        Place(bar,28,219,508,6);
        next.BackColor=Petrol; next.ForeColor=Color.White; next.FlatStyle=FlatStyle.Flat;
        next.Click+=async delegate { if(finished)Close();else await Install(); };
        Place(next,266,244,271,44);
        cancel.Text="Abbrechen";
        cancel.Click+=delegate { if(download!=null)download.Cancel();else if(!working)Close(); };
        Place(cancel,27,244,128,44);
        var source = new LinkLabel {Text="GNU AGPL · Lizenz und Quellcode speichern",LinkColor=Petrol,Font=new Font("Segoe UI",9)};
        source.LinkClicked+=delegate { SaveSource(); };
        Place(source,26,305,330,28);
        AcceptButton=next;
        CancelButton=cancel;
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if(working){e.Cancel=true;if(download!=null)download.Cancel();}
        };
        Ready();
    }

    void Place(Control c,int x,int y,int w,int h)
    {
        c.SetBounds(x,y,w,h);
        Controls.Add(c);
    }

    void SaveSource()
    {
        using(var dialog=new SaveFileDialog {FileName="InvoiceBridge-Setup-Quellen.zip",Filter="ZIP|*.zip"})
        {
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try {
                using(var output=new FileStream(dialog.FileName,FileMode.CreateNew,FileAccess.Write))
                using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Sources"))input.CopyTo(output);
            } catch {MessageBox.Show(this,"Bitte einen freien Dateinamen und einen beschreibbaren Ordner wählen.",Product);}
        }
    }

    internal static bool RuntimeReady(string directory)
    {
        try {
            foreach(var name in new[]{"msvcp140.dll","vcruntime140.dll","vcruntime140_1.dll"})
            {
                var info=FileVersionInfo.GetVersionInfo(Path.Combine(directory,name));
                if(new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart)<Minimum)return false;
            }
            return true;
        }catch{return false;}
    }

    void Ready()
    {
        needsRuntime=!RuntimeReady(Environment.SystemDirectory);
        bar.Visible=false;
        next.Enabled=cancel.Enabled=true;
        next.Text=needsRuntime?"Herunterladen und installieren":"Installieren";
        message.Text=needsRuntime?
            "Microsoft Visual C++ (x64) fehlt oder ist zu alt. Mit deiner Zustimmung lädt Setup die Laufzeit direkt von Microsoft (ca. 19 MB). Bitte bestätige anschließend das Microsoft-Setup. Dafür können Administratorrechte nötig sein. Danach wird InvoiceBridge installiert.":
            "Alle Voraussetzungen sind erfüllt. InvoiceBridge wird für dein Windows-Konto installiert. Eine Internetverbindung ist nicht erforderlich.\r\n\r\nDeine vorhandenen Einstellungen bleiben erhalten.";
    }

    void Finish(string text)
    {
        finished=true; bar.Visible=cancel.Visible=false;
        message.Text=text; next.Text="Schließen"; next.Enabled=true;
    }

    internal static void Verify(Stream input,long size,string hash)
    {
        input.Position=0;
        using(var sha=SHA256.Create())
            if(input.Length!=size || BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=hash)
                throw new InvalidDataException();
    }

    internal static void Extract(string setup,string path)
    {
        using(var input=File.OpenRead(setup))
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            if(input.Length<=MsiSize)throw new InvalidDataException();
            input.Seek(-MsiSize,SeekOrigin.End);
            input.CopyTo(output,1024*1024);
        }
    }

    internal static async Task Fetch(string path,CancellationToken token,IProgress<int> progress)
    {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        using(var http=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false}))
        using(var response=await http.GetAsync(MicrosoftUrl,HttpCompletionOption.ResponseHeadersRead,token))
        {
            response.EnsureSuccessStatusCode();
            using(var input=await response.Content.ReadAsStreamAsync())
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                byte[] buf=new byte[65536];
                int n;
                while((n=await input.ReadAsync(buf,0,buf.Length,token))>0)
                {
                    if(output.Length+n>RuntimeSize)throw new InvalidDataException();
                    await output.WriteAsync(buf,0,n,token);
                    progress.Report((int)(output.Length*100/RuntimeSize));
                }
            }
        }
        token.ThrowIfCancellationRequested();
        using(var file=File.OpenRead(path))Verify(file,RuntimeSize,RuntimeHash);
    }

    internal static string Outcome(int code,bool runtime)
    {
        if(code==3010 || code==1641)return runtime?
            "Bitte Windows neu starten und danach Setup.exe erneut öffnen.":"Die Installation erfordert einen Neustart. Bitte Windows neu starten.";
        if(code==1602 || code==1223 || code==unchecked((int)0x800704C7))return "Die Installation wurde abgebrochen.";
        if(code==1618 || code==unchecked((int)0x80070652))return "Eine andere Installation läuft. Bitte diese zuerst abschließen und Setup.exe erneut öffnen.";
        if(code==0 || runtime && (code==1638 || code==unchecked((int)0x80070666)))return null;
        return (runtime?"Microsoft Visual C++":"InvoiceBridge")+" konnte nicht installiert werden (Code "+code+"). Bitte Setup.exe erneut öffnen oder KIG Software Solutions kontaktieren.";
    }

    static int RunLocked(string path,bool runtime)
    {
        using(var file=File.OpenRead(path))
        {
            Verify(file,runtime?RuntimeSize:MsiSize,runtime?RuntimeHash:MsiHash);
            var info=runtime?new ProcessStartInfo(path,"/install /norestart"):
                new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),
                "/i \""+path+"\" /passive /norestart MSIRESTARTMANAGERCONTROL=Disable");
            info.UseShellExecute=runtime;
            info.WorkingDirectory=Environment.SystemDirectory;
            using(var p=Process.Start(info))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }

    async Task Install()
    {
        if(working)return;
        working=true;next.Enabled=false;cancel.Enabled=false;
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KIG","Setup-"+Guid.NewGuid().ToString("N"));
        var runtime=Path.Combine(folder,"VC_redist.x64.exe");
        var msi=Path.Combine(folder,"InvoiceBridge-Hassfa-1.1.0-win-x64.msi");
        bool fetching=false;
        try
        {
            Directory.CreateDirectory(folder);
            bar.Visible=true;bar.Style=ProgressBarStyle.Marquee;
            message.Text="Das Installationspaket wird geprüft …";
            var self=Application.ExecutablePath;
            await Task.Run(delegate {
                Extract(self,msi);
                using(var f=File.OpenRead(msi))Verify(f,MsiSize,MsiHash);
            });
            if(!RuntimeReady(Environment.SystemDirectory))
            {
                if(!needsRuntime){Ready();return;}
                fetching=true;
                message.Text="Microsoft Visual C++ (x64) wird von Microsoft geladen …";
                bar.Style=ProgressBarStyle.Continuous;bar.Value=0;cancel.Enabled=true;
                download=new CancellationTokenSource(TimeSpan.FromMinutes(5));
                try {
                    await Fetch(runtime,download.Token,new Progress<int>(v=>bar.Value=v));
                    download.Token.ThrowIfCancellationRequested();
                }finally{download.Dispose();download=null;cancel.Enabled=false;}
                fetching=false;
                message.Text="Bitte die Installation im Microsoft-Fenster bestätigen. Danach geht es automatisch weiter.";
                bar.Style=ProgressBarStyle.Marquee;
                var reason=Outcome(await Task.Run(()=>RunLocked(runtime,true)),true);
                if(reason!=null){Finish(reason);return;}
                if(!RuntimeReady(Environment.SystemDirectory)){
                    Finish("Die Laufzeit ist noch nicht verfügbar. Bitte Windows neu starten und Setup.exe erneut öffnen.");return;
                }
            }
            message.Text="InvoiceBridge wird installiert. Bitte das Fenster geöffnet lassen.";
            var result=Outcome(await Task.Run(()=>RunLocked(msi,false)),false);
            Finish(result??"Die Installation ist abgeschlossen.\r\n\r\nÖffne „InvoiceBridge für Haßfa“ im Startmenü. Die Stammdaten sind bereits eingerichtet.");
        }
        catch(OperationCanceledException){Finish("Download abgebrochen oder Zeitlimit erreicht. Bitte Setup.exe erneut öffnen.");}
        catch(InvalidDataException){Finish("Die Dateiprüfung ist fehlgeschlagen. Bitte ein neues Setup von KIG Software Solutions anfordern.");}
        catch(Win32Exception e){Finish(Outcome(e.NativeErrorCode,false)??"Installation nicht gestartet.");}
        catch(Exception){Finish(fetching?
            "Der Download von Microsoft ist fehlgeschlagen. Bitte die Internetverbindung prüfen und Setup.exe erneut öffnen.":
            "Installation fehlgeschlagen. Bitte freien Speicherplatz und Schreibrechte prüfen und Setup.exe erneut öffnen.");}
        finally
        {
            working=false;
            foreach(var path in new[]{runtime,msi})try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
            try{Directory.Delete(folder);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
#endif
