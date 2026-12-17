#!/usr/bin/env bash
# The EasyEcs.Native package as a user gets it (backlog N5): packs EasyEcs and EasyEcs.Native into a folder feed, checks
# the package (tools/native/check-package.sh), makes a fresh project outside the repository's build files that
# references EasyEcs.Native alone (its dependency brings EasyEcs and the generator), holds the smoke world
# (tests/EasyEcs.Native.Aot/SmokeWorld.cs) and publishes with PublishAot + NativeLib=Shared, then runs the smoke tests
# against that library and the bindings the packed writer wrote beside it (tests/EasyEcs.Native.Aot/smoke.sh --out).
#
#   tests/EasyEcs.Native.Package/package.sh [c] [rust] [node] [go]    (no language: all four)
#
# Everything lands in artifacts/native-package: feed/, the packages restored (packages/, never the user's NuGet cache,
# where a local pack would shadow the released version), app/, publish/. Restoring the dependencies (Nino) needs
# nuget.org. Needs what smoke.sh needs.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$root/artifacts/native-package"
version=$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' "$root/Directory.Build.props")
rm -rf "$out"
mkdir -p "$out/feed" "$out/app"

dotnet pack "$root/src/EasyEcs.Core/EasyEcs.Core.csproj" -c Release -o "$out/feed"
dotnet pack "$root/src/EasyEcs.Native/EasyEcs.Native.csproj" -c Release -o "$out/feed"
"$root/tools/native/check-package.sh" "$out/feed/EasyEcs.Native.$version.nupkg"

app="$out/app"
# The repository's Directory.Build.props / .targets would reach a project under it: empty ones stop the walk up.
echo '<Project/>' > "$app/Directory.Build.props"
echo '<Project/>' > "$app/Directory.Build.targets"
cat > "$app/nuget.config" <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear/>
    <add key="local" value="$out/feed"/>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json"/>
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="EasyEcs"/><package pattern="EasyEcs.Native"/></packageSource>
    <packageSource key="nuget.org"><package pattern="*"/></packageSource>
  </packageSourceMapping>
</configuration>
XML
cat > "$app/SmokePackage.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <OutputType>Library</OutputType>
        <TargetFramework>net10.0</TargetFramework>
        <ImplicitUsings>disable</ImplicitUsings>
        <Nullable>disable</Nullable>
        <PublishAot>true</PublishAot>
        <NativeLib>Shared</NativeLib>
        <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    </PropertyGroup>
    <ItemGroup>
        <PackageReference Include="EasyEcs.Native" Version="$version"/>
    </ItemGroup>
</Project>
XML
cp "$root/tests/EasyEcs.Native.Aot/SmokeWorld.cs" "$app/"
NUGET_PACKAGES="$out/packages" dotnet publish "$app/SmokePackage.csproj" -c Release -r linux-x64 -o "$out/publish"
test -f "$out/publish/easyecs/c/easyecs.g.h" || { echo "the packed writer wrote no bindings beside the library" >&2; exit 1; }
"$root/tests/EasyEcs.Native.Aot/smoke.sh" --out "$out/publish" --library SmokePackage "$@"
echo "EasyEcs.Native $version: the package published a world and every smoke test passed"
