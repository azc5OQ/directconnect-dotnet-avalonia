#!/bin/sh
# Builds DC++ Avalonia on Linux without an IDE: AppImage, folder or tar.gz, for amd64 or arm64.
# It asks for the target system, architecture and format, and offers to download the .NET SDK and appimagetool.
# The build scripts are plain POSIX sh. Unattended use: sh build-linux.sh --os linux --arch amd64 --format appimage --yes
exec sh "$(dirname "$0")/build/build.sh" "$@"
