#!/bin/sh
# Builds DC++ Avalonia for Windows, Linux or macOS without an IDE.
# build-linux.sh and build-mac.sh in the repository root start this script.
# The script is plain POSIX sh, so dash, busybox ash, bash and zsh run it the same way.
# It needs only curl or wget, tar, gzip and a SHA tool, which every Linux and macOS system has.
# The .NET SDK and all packages are downloaded into .tools, nothing is installed system-wide.
# Run it without options for questions, or pass --os, --arch, --format and --yes for unattended builds.
set -eu

SCRIPT_DIR=$(cd "$(dirname "$0")" && pwd)
# On Windows, common.sh starts this .bat script instead of continuing.
WINDOWS_SCRIPT=build-windows.bat
. "$SCRIPT_DIR/common.sh"

TARGET_OS=""
TARGET_ARCH=""
FORMAT=""

usage() {
  cat <<EOF
Usage: $(basename "$0") [--os windows|linux|macos] [--arch amd64|i386|arm64] [--format FORMAT] [--yes]

Formats:
  windows  folder, zip
  linux    appimage, folder, tar.gz (AppImage needs a Linux machine)
  macos    dmg, app, zip (dmg and signing need a Mac)

Without options the script asks for each value.
--yes downloads missing tools without asking.
EOF
}

while [ $# -gt 0 ]; do
  case $1 in
    --os)
      [ $# -ge 2 ] || die "--os needs a value."
      TARGET_OS=$2
      shift 2
      ;;
    --arch)
      [ $# -ge 2 ] || die "--arch needs a value."
      TARGET_ARCH=$2
      shift 2
      ;;
    --format)
      [ $# -ge 2 ] || die "--format needs a value."
      FORMAT=$2
      shift 2
      ;;
    --yes|-y)
      ASSUME_YES=1
      shift
      ;;
    --help|-h)
      usage
      exit 0
      ;;
    *)
      printf 'Unknown option: %s\n' "$1" >&2
      usage >&2
      exit 1
      ;;
  esac
done

# 1. Operating system
if [ -z "$TARGET_OS" ]; then
  TARGET_OS=$(choose "Which operating system is the build for?" "$HOST_OS" windows linux macos)
fi
contains "$TARGET_OS" windows linux macos || die "Unknown operating system: $TARGET_OS"

# 2. Architecture. .NET has 32-bit builds only for Windows.
if [ "$TARGET_OS" = windows ]; then
  ARCH_OPTIONS="amd64 i386 arm64"
else
  ARCH_OPTIONS="amd64 arm64"
fi
if [ -z "$TARGET_ARCH" ]; then
  if [ "$TARGET_OS" != windows ]; then
    note "Note: .NET has no 32-bit (i386) runtime for $TARGET_OS, so amd64 and arm64 are offered."
  fi
  # The option lists hold single words, so they are split on purpose.
  # shellcheck disable=SC2086
  TARGET_ARCH=$(choose "Which architecture?" "$HOST_ARCH" $ARCH_OPTIONS)
fi
# shellcheck disable=SC2086
contains "$TARGET_ARCH" $ARCH_OPTIONS || die "Architecture $TARGET_ARCH is not available for $TARGET_OS. Choose one of: $ARCH_OPTIONS"

# 3. Output format. AppImage needs Linux tools, dmg and code signing need macOS tools.
case $TARGET_OS in
  windows) FORMAT_OPTIONS="folder zip" ;;
  linux)
    if [ "$HOST_OS" = linux ]; then
      FORMAT_OPTIONS="appimage folder tar.gz"
    else
      FORMAT_OPTIONS="folder tar.gz"
    fi
    ;;
  macos)
    if [ "$HOST_OS" = macos ]; then
      FORMAT_OPTIONS="dmg app zip"
    else
      FORMAT_OPTIONS="app zip"
    fi
    ;;
esac
if [ -z "$FORMAT" ]; then
  if [ "$TARGET_OS" = linux ] && [ "$HOST_OS" != linux ]; then
    note "Note: an AppImage can only be built on Linux. Run build-linux.sh there for an AppImage."
  fi
  if [ "$TARGET_OS" = macos ] && [ "$HOST_OS" != macos ]; then
    note "Note: a dmg can only be built on a Mac. Run build-mac.sh there for a dmg."
  fi
  # shellcheck disable=SC2086
  FORMAT=$(choose "Which output format?" "$(first $FORMAT_OPTIONS)" $FORMAT_OPTIONS)
fi
# shellcheck disable=SC2086
contains "$FORMAT" $FORMAT_OPTIONS || die "Format $FORMAT is not available for $TARGET_OS on this machine. Choose one of: $FORMAT_OPTIONS"

# 4. .NET SDK. An installed .NET 10 SDK is used, otherwise one is downloaded into .tools.
find_dotnet

case $TARGET_OS in
  windows) RID_OS=win ;;
  linux) RID_OS=linux ;;
  macos) RID_OS=osx ;;
esac
case $TARGET_ARCH in
  amd64) RID_ARCH=x64 ;;
  i386) RID_ARCH=x86 ;;
  arm64) RID_ARCH=arm64 ;;
esac
RID="$RID_OS-$RID_ARCH"
OUT_NAME="dcpp-avalonia-$VERSION-$TARGET_OS-$TARGET_ARCH"
PUBLISH_DIR="$DIST/.publish/$OUT_NAME"

note "Building $APP_NAME $VERSION for $TARGET_OS $TARGET_ARCH ($RID) as $FORMAT"
printf 'The first build downloads the packages the project uses into %s.\n' "$NUGET_PACKAGES" >&2
rm -rf "$PUBLISH_DIR"
mkdir -p "$DIST"
# Without build servers no compiler process keeps running after the build and holds files in .tools.
"$DOTNET" publish "$APP_PROJECT" -c Release -r "$RID" --self-contained true --disable-build-servers -p:DebugType=None -p:DebugSymbols=false -o "$PUBLISH_DIR"
if [ "$TARGET_OS" != windows ]; then
  chmod +x "$PUBLISH_DIR/$EXE_NAME"
fi

make_zip() {
  rm -f "$2"
  if [ "$HOST_OS" = macos ]; then
    ditto -c -k --keepParent "$1" "$2"
    return 0
  fi
  if command -v zip >/dev/null 2>&1; then
    (cd "$(dirname "$1")" && zip -qr "$2" "$(basename "$1")")
    return 0
  fi
  if command -v python3 >/dev/null 2>&1; then
    (cd "$(dirname "$1")" && python3 -m zipfile -c "$2" "$(basename "$1")")
    return 0
  fi
  die "zip or python3 is needed to create $2"
}

# Replaces the program files in a build folder with the new build. The folders "data" and "downloads" stay,
# because the client keeps its settings and downloaded files there when it is started from this folder.
copy_fresh() {
  mkdir -p "$2"
  for _f_entry in "$2"/* "$2"/.[!.]*; do
    case $(basename "$_f_entry") in
      data|downloads) ;;
      *) rm -rf "$_f_entry" ;;
    esac
  done
  cp -R "$1/." "$2/"
}

build_windows() {
  _b_folder="$DIST/$OUT_NAME"
  copy_fresh "$PUBLISH_DIR" "$_b_folder"
  if [ "$FORMAT" = zip ]; then
    # The archive is packed from the publish output, so it never contains the "data" and "downloads" folders
    # of a client that was started from the build folder.
    make_zip "$PUBLISH_DIR" "$DIST/$OUT_NAME.zip"
    write_checksum "$DIST/$OUT_NAME.zip"
    RESULT="$DIST/$OUT_NAME.zip"
    return 0
  fi
  RESULT=$_b_folder
}

ensure_appimagetool() {
  _a_tool="$TOOLS/appimagetool-$(uname -m).AppImage"
  if [ -x "$_a_tool" ]; then
    APPIMAGETOOL=$_a_tool
    return 0
  fi
  if command -v appimagetool >/dev/null 2>&1; then
    APPIMAGETOOL=$(command -v appimagetool)
    return 0
  fi
  note "appimagetool is needed for an AppImage. It can be downloaded into $TOOLS (about 10 MB)."
  confirm "Download appimagetool now?" || die "Without appimagetool only the folder and tar.gz formats are available."
  mkdir -p "$TOOLS"
  download "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$(uname -m).AppImage" "$_a_tool"
  chmod +x "$_a_tool"
  APPIMAGETOOL=$_a_tool
}

build_linux() {
  if [ "$FORMAT" = folder ] || [ "$FORMAT" = tar.gz ]; then
    _b_folder="$DIST/$OUT_NAME"
    cp "$ROOT/packaging/linux/dcavalonia.desktop" "$PUBLISH_DIR/"
    cp "$ROOT/packaging/icons/dcavalonia-256.png" "$PUBLISH_DIR/dcavalonia.png"
    chmod -R a+rX "$PUBLISH_DIR"
    copy_fresh "$PUBLISH_DIR" "$_b_folder"
    RESULT=$_b_folder
    if [ "$FORMAT" = tar.gz ]; then
      # Packed from the publish output, so the archive never contains the "data" and "downloads" folders of a started client.
      (cd "$DIST/.publish" && tar -cf - "$OUT_NAME" | gzip -9 > "$DIST/$OUT_NAME.tar.gz")
      write_checksum "$DIST/$OUT_NAME.tar.gz"
      RESULT="$DIST/$OUT_NAME.tar.gz"
    fi
    return 0
  fi
  _b_appdir="$DIST/.publish/$OUT_NAME.AppDir"
  rm -rf "$_b_appdir"
  mkdir -p "$_b_appdir/usr/bin" "$_b_appdir/usr/share/applications" "$_b_appdir/usr/share/icons/hicolor/256x256/apps"
  cp -R "$PUBLISH_DIR/." "$_b_appdir/usr/bin/"
  cp "$ROOT/packaging/linux/AppRun" "$_b_appdir/AppRun"
  chmod +x "$_b_appdir/AppRun" "$_b_appdir/usr/bin/$EXE_NAME"
  cp "$ROOT/packaging/linux/dcavalonia.desktop" "$_b_appdir/dcavalonia.desktop"
  cp "$ROOT/packaging/linux/dcavalonia.desktop" "$_b_appdir/usr/share/applications/dcavalonia.desktop"
  cp "$ROOT/packaging/icons/dcavalonia-256.png" "$_b_appdir/dcavalonia.png"
  cp "$ROOT/packaging/icons/dcavalonia-256.png" "$_b_appdir/usr/share/icons/hicolor/256x256/apps/dcavalonia.png"
  # Other users run the AppImage too, so every file needs read permission and every folder execute permission for all.
  chmod -R a+rX "$_b_appdir"
  ensure_appimagetool
  _b_arch=x86_64
  if [ "$TARGET_ARCH" = arm64 ]; then
    _b_arch=aarch64
  fi
  # APPIMAGE_EXTRACT_AND_RUN lets appimagetool run without FUSE, which containers and CI machines often lack.
  ARCH=$_b_arch APPIMAGE_EXTRACT_AND_RUN=1 "$APPIMAGETOOL" "$_b_appdir" "$DIST/$OUT_NAME.AppImage"
  write_checksum "$DIST/$OUT_NAME.AppImage"
  RESULT="$DIST/$OUT_NAME.AppImage"
}

build_macos() {
  _b_container="$DIST/$OUT_NAME"
  _b_bundle="$_b_container/$APP_NAME.app"
  # Only the app bundle is replaced. The client keeps its files in the folder DcAvalonia-files beside the bundle.
  rm -rf "$_b_bundle"
  mkdir -p "$_b_bundle/Contents/MacOS" "$_b_bundle/Contents/Resources"
  cp -R "$PUBLISH_DIR/." "$_b_bundle/Contents/MacOS/"
  sed -e "s/@VERSION@/$VERSION/g" "$ROOT/packaging/macos/Info.plist" > "$_b_bundle/Contents/Info.plist"
  chmod +x "$_b_bundle/Contents/MacOS/$EXE_NAME"
  if [ "$HOST_OS" = macos ]; then
    _b_iconset="$DIST/.publish/dcavalonia.iconset"
    rm -rf "$_b_iconset"
    mkdir -p "$_b_iconset"
    for _b_size in 16 32 128 256 512; do
      sips -z "$_b_size" "$_b_size" "$ROOT/packaging/icons/dcavalonia-1024.png" --out "$_b_iconset/icon_${_b_size}x${_b_size}.png" >/dev/null
      sips -z "$((_b_size * 2))" "$((_b_size * 2))" "$ROOT/packaging/icons/dcavalonia-1024.png" --out "$_b_iconset/icon_${_b_size}x${_b_size}@2x.png" >/dev/null
    done
    iconutil -c icns "$_b_iconset" -o "$_b_bundle/Contents/Resources/dcavalonia.icns"
    # macOS on Apple silicon only starts signed programs. An ad-hoc signature is enough for a local build.
    codesign --force --deep --sign - "$_b_bundle"
  else
    note "Note: the app icon and the code signature are added only when building on a Mac."
    printf '      Before starting an arm64 build on a Mac, run: codesign --force --deep --sign - "%s.app"\n' "$APP_NAME" >&2
  fi
  RESULT=$_b_bundle
  if [ "$FORMAT" = zip ]; then
    make_zip "$_b_bundle" "$DIST/$OUT_NAME.zip"
    write_checksum "$DIST/$OUT_NAME.zip"
    RESULT="$DIST/$OUT_NAME.zip"
    return 0
  fi
  if [ "$FORMAT" = dmg ]; then
    _b_staging="$DIST/.publish/$OUT_NAME.dmg-staging"
    rm -rf "$_b_staging"
    mkdir -p "$_b_staging"
    cp -R "$_b_bundle" "$_b_staging/"
    ln -s /Applications "$_b_staging/Applications"
    hdiutil create -volname "$APP_NAME" -srcfolder "$_b_staging" -ov -format UDZO "$DIST/$OUT_NAME.dmg"
    write_checksum "$DIST/$OUT_NAME.dmg"
    RESULT="$DIST/$OUT_NAME.dmg"
  fi
}

RESULT=""
case $TARGET_OS in
  windows) build_windows ;;
  linux) build_linux ;;
  macos) build_macos ;;
esac

printf '\nDone. The build is in %s\n' "$RESULT"
if [ "$TARGET_OS" = linux ] && [ "$HOST_OS" != linux ]; then
  printf 'Note: archives made outside Linux may lose the executable flag. Run chmod +x %s after extracting.\n' "$EXE_NAME"
fi
