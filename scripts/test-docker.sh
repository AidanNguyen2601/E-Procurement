#!/usr/bin/env bash
# Chạy bộ test trong container .NET 10 SDK (dùng khi máy bị chặn nạp DLL chưa ký hoặc thiếu .NET 10).
# Mã nguồn được mount chỉ-đọc và sao chép (bỏ bin/obj/.git, và mobile/ – build Android nặng vài GB) nên không ảnh hưởng thư mục build trên máy.
# Dùng: scripts/test-docker.sh [đối số dotnet test, ví dụ --filter "FullyQualifiedName~Sod"]
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$(pwd -W 2>/dev/null || pwd)"
MSYS_NO_PATHCONV=1 docker run --rm -v "$ROOT:/src:ro" mcr.microsoft.com/dotnet/sdk:10.0 bash -c '
  mkdir /work && cd /src && tar --exclude=bin --exclude=obj --exclude=.git --exclude=./mobile -cf - . | tar -xf - -C /work
  cd /work && dotnet test tests/EProcurement.Tests "$@"' _ "$@"
