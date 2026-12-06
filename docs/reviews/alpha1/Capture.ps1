param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$root=(Resolve-Path "$PSScriptRoot/../../..").Path
$probe=Join-Path ([IO.Path]::GetTempPath()) ('as-ui-'+[Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $probe|Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
<ItemGroup>
<ProjectReference Include="$root/src/Animusphere.Desktop/Animusphere.Desktop.csproj"/>
<ProjectReference Include="$root/experiments/M-Preview/src/Animusphere.ModePreview3D.App/Animusphere.ModePreview3D.App.csproj"/>
</ItemGroup>
</Project>
"@ | Set-Content "$probe/check.csproj"
$extension=@'
        editor.ValidateAndFreeze();
        if (!editor.SectionPreview.Contains("MPa")) throw new Exception(editor.SectionPreview);
        editor.Section.ThicknessText = "-1";
        if (editor.SectionPreview.Contains("MPa")) throw new Exception("Stale values");
        editor.Section.ThicknessText = thickness;
        editor.ValidateAndFreeze();
        Console.WriteLine(editor.SectionPreview);
        Flush();
        var size =
'@
$mode=@'
        window.Close();
        var mode = new Animusphere.ModePreview3D.App.MainWindow();
        mode.Show();
        Dispatcher.UIThread.RunJobs();
        mode.UpdateLayout();
        mode.Viewport.ExportViewportPng(args[1]);
        mode.Close();
'@
(Get-Content -Raw "$PSScriptRoot/../p2/Check.cs.in").Replace('var size =',$extension).Replace('window.Close();',$mode).Replace('image.Save(args[0]);','image.Save(args[0],new PngBitmapEncoderOptions());') | Set-Content "$probe/Check.cs"
dotnet run --project $probe -c Release -- "$Package/proof/editor.png" "$Package/proof/viewport.png"
