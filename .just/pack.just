set windows-shell := ["powershell.exe", "-NoLogo", "-NoProfile", "-Command"]

dotnet := "C:/Program Files/dotnet/dotnet.exe"
nuget := "nuget"
root := justfile_directory()
project := root / "VL.Fu/src/VL.Fu.csproj"
tests := root / "VL.Fu.Tests/VL.Fu.Tests.csproj"
nuspec := root / ".nuget/VL.Fu.nuspec"
out_dir := root / "artifacts"

# Build Release, run tests, and pack VL.Fu into artifacts/ (defaults to current HEAD tag, or 0.0.0)
[default]
all version="":
    @$ver = '{{version}}'; \
    if (-not $ver) { \
        $tag = (git -C '{{root}}' describe --tags --exact-match 2>$null); \
        if ($LASTEXITCODE -eq 0 -and $tag) { \
            $ver = $tag.Trim() -replace '^v', '' \
        } else { \
            $ver = '0.0.0' \
        } \
    }; \
    $stage = [IO.Path]::GetFullPath('{{out_dir}}/.stage'); \
    $stageLib = "$stage\VL.Fu\lib\net8.0"; \
    $testStage = "$stage\tests"; \
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }; \
    Write-Host "[test] VL.Fu.Tests (Release)"; \
    & '{{dotnet}}' test '{{tests}}' -c Release --output $testStage -nologo -v minimal; \
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }; \
    Write-Host "[build] VL.Fu (Release)"; \
    & '{{dotnet}}' build '{{project}}' -c Release --output $stageLib -nologo -v minimal; \
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }; \
    $stageNuspecDir = "$stage\.nuget"; \
    $null = New-Item -ItemType Directory -Force $stageNuspecDir; \
    Copy-Item '{{nuspec}}' "$stageNuspecDir\VL.Fu.nuspec"; \
    Copy-Item '{{root}}/README.md' "$stage\README.md"; \
    Copy-Item '{{root}}/LICENSE' "$stage\LICENSE"; \
    Copy-Item '{{root}}/VL.Fu/*.vl' "$stage\VL.Fu\"; \
    if (Test-Path '{{root}}/VL.Fu/help') { Copy-Item '{{root}}/VL.Fu/help' "$stage\VL.Fu\help" -Recurse }; \
    $null = New-Item -ItemType Directory -Force '{{out_dir}}'; \
    Write-Host "[pack] VL.Fu $ver -> artifacts/"; \
    & '{{nuget}}' pack "$stageNuspecDir\VL.Fu.nuspec" -Version $ver -OutputDirectory '{{out_dir}}'; \
    $code = $LASTEXITCODE; \
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }; \
    exit $code
