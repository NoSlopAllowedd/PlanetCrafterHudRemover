#!/usr/bin/env sh
set -eu

PROJECT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
OUTPUT_DIR="$PROJECT_DIR/output"

dotnet build "$PROJECT_DIR/HudRemover.csproj" -c Release
mkdir -p "$OUTPUT_DIR"
cp "$PROJECT_DIR/bin/Release/netstandard2.1/HudRemover.dll" "$OUTPUT_DIR/"

printf 'Build complete: %s\n' "$OUTPUT_DIR/HudRemover.dll"
