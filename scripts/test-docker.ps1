# Chạy bộ test trong container .NET 10 SDK (xem test-docker.sh). Dùng: scripts\test-docker.ps1 [đối số dotnet test]
$root = Resolve-Path "$PSScriptRoot\.."
docker run --rm -v "${root}:/src:ro" mcr.microsoft.com/dotnet/sdk:10.0 bash -c 'mkdir /work && cd /src && tar --exclude=bin --exclude=obj --exclude=.git -cf - . | tar -xf - -C /work && cd /work && dotnet test tests/EProcurement.Tests "$@"' _ @args
exit $LASTEXITCODE
