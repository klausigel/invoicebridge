# SPDX-License-Identifier: AGPL-3.0-or-later
"""Run the actual validation subprocess wrapper with a deterministic report producer."""
from pathlib import Path
import subprocess, tempfile
root=Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='InvoiceBridge-report-') as tmp:
    work=Path(tmp)
    (work/'test.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
<ImplicitUsings>enable</ImplicitUsings><AssemblyName>InvoiceBridge.Desktop</AssemblyName></PropertyGroup>
<ItemGroup><ProjectReference Include="'''+str(root/'Kig.InvoiceBridge.csproj')+'''"/>
</ItemGroup></Project>''')
    (work/'Test.cs').write_text(r'''
using Core = Kig.InvoiceBridge.Program;
using Kig.InvoiceBridge;
if (args.Length != 0) {
    var count=File.ReadAllText("count").Length;
    File.AppendAllText("count","x");
    string mode=File.ReadAllText("mode");
    if (mode=="missing" || (mode=="recover" && count==0))return 0;
    if (mode=="noise"){Console.Write("redacted-sentinel");return 7;}
    if (mode=="broken"){Console.Write("<incomplete");return 0;}
    bool ok=mode!="invalid";
    if(args.Contains("--flavour"))
        Console.Write($"<r><validationReport isCompliant='{(ok?"true":"false")}'><details passedRules='5' passedChecks='8'/></validationReport></r>");
    else Console.Write($"<r><summary status='{(ok?"valid":"invalid")}'/></r>");
    return mode=="exit" || !ok ? 2 : 0;
}
var self=Environment.ProcessPath;
foreach(var stage in new[]{"xml","hybrid-validation","pdfa-validation"}){
    foreach(var mode in new[]{"ok","recover","missing","noise","broken","invalid","exit","single","cancel"}){
        var dir=Directory.CreateDirectory(Path.Combine("cases",stage,mode)).FullName;
        var count=Path.Combine(dir,"count");
        File.WriteAllText(count,"");
        File.WriteAllText(Path.Combine(dir,"mode"),mode is "single" or "cancel" ? "missing" : mode);
        AppContext.SetSwitch("InvoiceBridge.FastLocalTools",mode!="single");
        using var cts=new CancellationTokenSource();
        if(mode=="cancel") _=Task.Run(async ()=>{
            while(new FileInfo(count).Length==0)await Task.Delay(10);
            await Task.Delay(80);cts.Cancel();
        });
        var result="";
        try{
            bool valid=stage=="pdfa-validation"
                ? (await Core.CheckPdfAAsync(new ToolPaths(self,"","","",Path.Combine(dir,"vera.jar")),"dummy",dir,cts.Token)).Valid
                : await Core.CheckMustangAsync(self,"dummy","dummy",Path.Combine(dir,stage),cts.Token);
            result=valid?"valid":"invalid";
        }catch(InvalidDataException e){
            if(e.Message.Contains("sentinel"))throw;
            if(mode=="noise" && (!e.Message.Contains("Code 7")||!e.Message.Contains(stage=="pdfa-validation"?"veraPDF":"Mustang")))throw;
            result="blocked";
        }catch(OperationCanceledException){result="cancel";}
        int attempts=File.ReadAllText(count).Length;
        string expected=mode switch {"ok" or "recover"=>"valid","invalid"=>"invalid","cancel"=>"cancel",_=>"blocked"};
        if(result!=expected || attempts!=(mode is "missing" or "noise" or "recover"?2:1))
            throw new Exception($"{stage} {mode} {result} {attempts}");
    }
    Console.WriteLine($"PASS {stage} 9 cases");
}
return 0;
''',encoding='utf-8')
    subprocess.run(['dotnet','build',work/'test.csproj','-r','win-x64','--source',root/'.packages',
        '--artifacts-path',work/'artifacts','-p:IncludeLocalInvoiceConfig=false','-p:NuGetAudit=false','-v:q'],check=True,cwd=root)
    exe=next((work/'artifacts/bin').rglob('InvoiceBridge.Desktop.exe'))
    subprocess.run([exe],cwd=work,timeout=90,check=True)
