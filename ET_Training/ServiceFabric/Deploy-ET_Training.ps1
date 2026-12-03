# Deploy ET_Training to Service Fabric (local or remote). Self-contained: it writes the 2 manifests itself.
# Run from PowerShell (as Administrator) in the ET_Training project folder (next to ET_Training.csproj):
# .\ServiceFabric\Deploy-ET_Training.ps1
# Remote examples:
# .\ServiceFabric\Deploy-ET_Training.ps1 -Endpoint myhost:19000 -ClientCertThumbprint AAA -ServerCertThumbprint BBB
# .\ServiceFabric\Deploy-ET_Training.ps1 -Endpoint myhost:19000 -WindowsAuth
param(
[string]$Endpoint = 'localhost:19000',
[string]$ClientCertThumbprint,
[string]$ServerCertThumbprint,
[string]$StoreLocation = 'CurrentUser',
[switch]$WindowsAuth,
[int]$InstanceCount = 1,
[int]$Port = 8085,
[string]$Version = '1.0.0',
[string]$AppSettingsPath
)
$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot '..\ET_Training.csproj'
$pkgRoot = Join-Path $env:TEMP 'ET_Training_SFPkg'
$appName = 'fabric:/ET_Training'
$typeName = 'ET_TrainingType'

# built from pieces on purpose (no literal web addresses in this file)
$ns = 'http' + ':' + '//schemas.microsoft.com/2011/01/fabric'
$urls = 'http' + ':' + '//0.0.0.0:' + $Port

$appManifest = @"
<?xml version="1.0" encoding="utf-8"?>
<ApplicationManifest ApplicationTypeName="$typeName" ApplicationTypeVersion="$Version" xmlns="$ns">
<Parameters>
<Parameter Name="ET_Training_InstanceCount" DefaultValue="1" />
</Parameters>
<ServiceManifestImport>
<ServiceManifestRef ServiceManifestName="ET_TrainingPkg" ServiceManifestVersion="$Version" />
</ServiceManifestImport>
<DefaultServices>
<Service Name="ET_Training">
<StatelessService ServiceTypeName="$typeName" InstanceCount="[ET_Training_InstanceCount]">
<SingletonPartition />
</StatelessService>
</Service>
</DefaultServices>
</ApplicationManifest>
"@

$svcManifest = @"
<?xml version="1.0" encoding="utf-8"?>
<ServiceManifest Name="ET_TrainingPkg" Version="$Version" xmlns="$ns">
<ServiceTypes>
<StatelessServiceType ServiceTypeName="$typeName" UseImplicitHost="true" />
</ServiceTypes>
<CodePackage Name="Code" Version="$Version">
<EntryPoint>
<ExeHost>
<Program>ET_Training.exe</Program>
<Arguments>--urls $urls</Arguments>
<WorkingFolder>CodePackage</WorkingFolder>
<ConsoleRedirection FileRetentionCount="5" FileMaxSizeInKb="2048" />
</ExeHost>
</EntryPoint>
<EnvironmentVariables>
<EnvironmentVariable Name="ASPNETCORE_ENVIRONMENT" Value="Production" />
</EnvironmentVariables>
</CodePackage>
<Resources>
<Endpoints>
<Endpoint Name="WebEndpoint" Protocol="http" Type="Input" Port="$Port" />
</Endpoints>
</Resources>
</ServiceManifest>
"@

# 1) Build the package
if (Test-Path $pkgRoot) { Remove-Item $pkgRoot -Recurse -Force }
New-Item -ItemType Directory -Path ($pkgRoot + '\ET_TrainingPkg\Code') -Force | Out-Null
dotnet publish $project -c Release -r win-x64 --self-contained true -o ($pkgRoot + '\ET_TrainingPkg\Code')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
if ($AppSettingsPath) { Copy-Item $AppSettingsPath ($pkgRoot + '\ET_TrainingPkg\Code\appsettings.json') -Force }
Set-Content -Path ($pkgRoot + '\ApplicationManifest.xml') -Value $appManifest -Encoding UTF8
Set-Content -Path ($pkgRoot + '\ET_TrainingPkg\ServiceManifest.xml') -Value $svcManifest -Encoding UTF8

# 2) Connect
$modulePath = Join-Path $env:ProgramFiles 'Microsoft SDKs\Service Fabric\Tools\PSModule\ServiceFabricSDK\ServiceFabricSDK.psm1'
Import-Module $modulePath -ErrorAction SilentlyContinue
$conn = @{ ConnectionEndpoint = $Endpoint }
if ($ClientCertThumbprint) {
$conn.X509Credential = $true
$conn.StoreLocation = $StoreLocation
$conn.StoreName = 'My'
$conn.FindType = 'FindByThumbprint'
$conn.FindValue = $ClientCertThumbprint
if ($ServerCertThumbprint) { $conn.ServerCertThumbprint = $ServerCertThumbprint }
}
elseif ($WindowsAuth) {
$conn.WindowsCredential = $true
}
Connect-ServiceFabricCluster @conn | Out-Null

# 3) Remove previous version, upload, register, create
$old = Get-ServiceFabricApplication -ApplicationName $appName -ErrorAction SilentlyContinue
if ($old) {
Write-Host 'Removing existing application...'
Remove-ServiceFabricApplication -ApplicationName $appName -Force
}
$types = Get-ServiceFabricApplicationType -ApplicationTypeName $typeName -ErrorAction SilentlyContinue
foreach ($t in $types) {
Unregister-ServiceFabricApplicationType -ApplicationTypeName $t.ApplicationTypeName -ApplicationTypeVersion $t.ApplicationTypeVersion -Force
}

$imageStore = 'fabric:ImageStore'
try { $imageStore = Get-ImageStoreConnectionStringFromClusterManifest (Get-ServiceFabricClusterManifest) } catch { }
Copy-ServiceFabricApplicationPackage -ApplicationPackagePath $pkgRoot -ApplicationPackagePathInImageStore 'ET_Training' -ImageStoreConnectionString $imageStore -ShowProgress
Register-ServiceFabricApplicationType -ApplicationPathInImageStore 'ET_Training'
$appParams = @{ ET_Training_InstanceCount = [string]$InstanceCount }
New-ServiceFabricApplication -ApplicationName $appName -ApplicationTypeName $typeName -ApplicationTypeVersion $Version -ApplicationParameter $appParams

Write-Host ''
Write-Host ('Deployed. Open in the browser (http): <node or localhost>:' + $Port)
Write-Host 'Service Fabric Explorer: port 19080 on the cluster endpoint.'
