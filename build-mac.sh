#!/bin/sh
# Builds DC++ Avalonia on macOS without an IDE: dmg, .app bundle or zip, for Apple silicon (arm64) or Intel (amd64).
# It asks for the target system, architecture and format, and offers to download the .NET SDK.
# The build scripts are plain POSIX sh. Unattended use: sh build-mac.sh --os macos --arch arm64 --format dmg --yes
exec sh "$(dirname "$0")/build/build.sh" "$@"
