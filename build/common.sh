# Shared part of build.sh and build-android.sh, loaded with a dot. Plain POSIX sh.
# The loading script first sets SCRIPT_DIR to the build folder and WINDOWS_SCRIPT to the .bat script in the repository root
# that does the same build on Windows.
# It finds the host system, offers questions and downloads, and finds or downloads the .NET SDK into .tools.

ROOT=$(cd "$SCRIPT_DIR/.." && pwd)
APP_PROJECT="$ROOT/src/DcAvalonia.App/DcAvalonia.App.csproj"
TOOLS="$ROOT/.tools"
DIST="$ROOT/dist"
APP_NAME="DC++ Avalonia"
EXE_NAME="DcAvalonia"
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/Directory.Build.props" | head -n 1)
DOTNET_FEED="https://builds.dotnet.microsoft.com/dotnet"
DOTNET_CHANNEL="10.0"
ASSUME_YES=${ASSUME_YES:-0}

case $(uname -s) in
  Linux*) HOST_OS=linux ;;
  Darwin*) HOST_OS=macos ;;
  MINGW*|MSYS*|CYGWIN*) HOST_OS=windows ;;
  *) HOST_OS=linux ;;
esac

# Git Bash, MSYS2 and Cygwin run on Windows. The SDK download of these scripts is for Linux and macOS.
# On Windows the .bat script named by WINDOWS_SCRIPT does the same build with Windows PowerShell.
# This function starts that script and does not return. It runs before the first question, because the build cannot continue
# here after the questions. Without this, the script asked all questions first and then stopped, and Git Bash closed its window
# at once, so the message could not be read.
run_windows_script() {
  _r_script=$(cygpath -w "$ROOT/$WINDOWS_SCRIPT")
  # Git Bash and MSYS2 change arguments that start with / into Windows paths, which turns /c into C:\.
  # These two variables turn that change off. Cygwin does not change arguments and ignores them.
  MSYS_NO_PATHCONV=1
  MSYS2_ARG_CONV_EXCL='*'
  export MSYS_NO_PATHCONV MSYS2_ARG_CONV_EXCL
  if [ $# -eq 0 ]; then
    # Without options the .bat script asks the questions in a new console window. Git Bash closes its own window when this
    # script ends, and PowerShell questions do not receive key presses reliably inside the Git Bash window.
    printf '%s\n' "This is Windows, so $WINDOWS_SCRIPT does the build. It opens in a new window." >&2
    cmd.exe /c start "DC++ Avalonia build" cmd.exe /c "$_r_script"
    exit 0
  fi
  # With options the .bat script runs in this terminal, so a script that calls this one gets its exit code.
  # Each option gets the name of the PowerShell parameter, for example --os becomes -Os. Values pass unchanged.
  _r_count=$#
  while [ "$_r_count" -gt 0 ]; do
    case $1 in
      --os) _r_word=-Os ;;
      --arch) _r_word=-Arch ;;
      --format) _r_word=-Format ;;
      --yes|-y) _r_word=-Yes ;;
      --help|-h) _r_word=-? ;;
      *) _r_word=$1 ;;
    esac
    shift
    set -- "$@" "$_r_word"
    _r_count=$((_r_count - 1))
  done
  exec cmd.exe /c "$_r_script" "$@"
}

if [ "$HOST_OS" = windows ]; then
  run_windows_script "$@"
fi

# The variables below are exported after the Windows check, because Git Bash paths such as /f/project
# do not work in the PowerShell build that the check starts.
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
# Packages and the first-run files of the SDK stay in .tools, so deleting the project folder removes everything the build downloaded.
NUGET_PACKAGES=${NUGET_PACKAGES:-$TOOLS/nuget}
DOTNET_CLI_HOME=${DOTNET_CLI_HOME:-$TOOLS}
# NuGet also keeps a copy of every downloaded package file in its HTTP cache, by default in ~/.local/share/NuGet/http-cache
# or ~/.nuget. The first build writes about 700 MB there, so the cache is moved into .tools as well.
NUGET_HTTP_CACHE_PATH=${NUGET_HTTP_CACHE_PATH:-$TOOLS/nuget-http-cache}
export NUGET_PACKAGES DOTNET_CLI_HOME NUGET_HTTP_CACHE_PATH
# Many systems keep /tmp in memory with a few GB of room, and the Android workload alone downloads more than that.
TMPDIR="$TOOLS/tmp"
mkdir -p "$TMPDIR"
export TMPDIR

case $(uname -m) in
  aarch64|arm64) HOST_ARCH=arm64 ;;
  *) HOST_ARCH=amd64 ;;
esac

die() {
  printf '%s\n' "$*" >&2
  exit 1
}

note() {
  printf '\n%s\n' "$*" >&2
}

# Prints a numbered menu on stderr and the chosen value on stdout, so command substitution only captures the answer.
# Arguments: prompt, default, then the options. An empty answer or the end of input picks the default.
choose() {
  _c_prompt=$1
  _c_default=$2
  shift 2
  printf '\n%s\n' "$_c_prompt" >&2
  _c_index=1
  for _c_option in "$@"; do
    _c_marker=""
    if [ "$_c_option" = "$_c_default" ]; then
      _c_marker=" (default)"
    fi
    printf '  %s) %s%s\n' "$_c_index" "$_c_option" "$_c_marker" >&2
    _c_index=$((_c_index + 1))
  done
  while :; do
    printf 'Choice [%s]: ' "$_c_default" >&2
    read -r _c_answer || _c_answer=""
    if [ -z "$_c_answer" ]; then
      printf '%s\n' "$_c_default"
      return 0
    fi
    case $_c_answer in
      *[!0-9]*) ;;
      *)
        if [ "$_c_answer" -ge 1 ] && [ "$_c_answer" -le $# ]; then
          eval "printf '%s\n' \"\${$_c_answer}\""
          return 0
        fi
        ;;
    esac
    for _c_option in "$@"; do
      if [ "$_c_option" = "$_c_answer" ]; then
        printf '%s\n' "$_c_answer"
        return 0
      fi
    done
    printf 'Enter a number from 1 to %s.\n' "$#" >&2
  done
}

# Asks a yes or no question where Enter means yes. --yes answers yes without asking.
confirm() {
  if [ "$ASSUME_YES" = 1 ]; then
    return 0
  fi
  printf '%s [Y/n]: ' "$1" >&2
  read -r _y_answer || _y_answer=""
  case $_y_answer in
    ""|y|Y|yes|Yes|YES) return 0 ;;
    *) return 1 ;;
  esac
}

contains() {
  _k_value=$1
  shift
  for _k_option in "$@"; do
    if [ "$_k_option" = "$_k_value" ]; then
      return 0
    fi
  done
  return 1
}

first() {
  printf '%s\n' "$1"
}

download() {
  if command -v curl >/dev/null 2>&1; then
    curl -fL --retry 3 -o "$2" "$1"
    return 0
  fi
  if command -v wget >/dev/null 2>&1; then
    wget -O "$2" "$1"
    return 0
  fi
  die "curl or wget is needed to download $1"
}

download_text() {
  if command -v curl >/dev/null 2>&1; then
    curl -fsSL --retry 3 "$1"
    return 0
  fi
  if command -v wget >/dev/null 2>&1; then
    wget -qO- "$1"
    return 0
  fi
  die "curl or wget is needed to download $1"
}

# Prints the SHA hash of a file. Arguments: 256 or 512, then the file.
sha_of() {
  if command -v "sha${1}sum" >/dev/null 2>&1; then
    "sha${1}sum" "$2" | cut -d ' ' -f 1
    return 0
  fi
  if command -v shasum >/dev/null 2>&1; then
    shasum -a "$1" "$2" | cut -d ' ' -f 1
    return 0
  fi
  die "sha${1}sum or shasum is needed to check $2"
}

# Writes a .sha256 file in the format sha256sum reads, so downloads can be checked.
write_checksum() {
  _w_hash=$(sha_of 256 "$1")
  printf '%s  %s\n' "$_w_hash" "$(basename "$1")" > "$1.sha256"
}

# Unpacks a .tar.gz archive into a folder with only gzip and tar, which every system has.
unpack_tar_gz() {
  mkdir -p "$2"
  (cd "$2" && gzip -dc "$1" | tar -xf -)
}

case $HOST_OS in
  macos) SDK_OS=osx ;;
  *) SDK_OS=linux ;;
esac
# Alpine and other musl based systems need the musl build of the SDK.
if [ "$HOST_OS" = linux ] && ldd --version 2>&1 | grep -qi musl; then
  SDK_OS=linux-musl
fi
case $HOST_ARCH in
  arm64) SDK_ARCH=arm64 ;;
  *) SDK_ARCH=x64 ;;
esac
# Each host system gets its own folder, so a Windows build and a WSL build in the same folder do not mix their SDKs.
LOCAL_DOTNET_DIR="$TOOLS/dotnet-$SDK_OS-$SDK_ARCH"

# Downloads the latest .NET 10 SDK into .tools after asking, and checks it against Microsoft's SHA-512 file.
install_local_dotnet() {
  note "The .NET 10 SDK can be downloaded into $LOCAL_DOTNET_DIR (about 250 MB, about 1 GB on disk with the packages). Nothing is installed system-wide."
  confirm "Download the .NET 10 SDK now?" || die "The build needs the .NET 10 SDK: https://dotnet.microsoft.com/download"
  mkdir -p "$TOOLS"
  _s_version=$(download_text "$DOTNET_FEED/Sdk/$DOTNET_CHANNEL/latest.version" | tr -d '\r' | grep -E '^[0-9]+\.[0-9]+\.[0-9]+' | tail -n 1)
  [ -n "$_s_version" ] || die "The latest .NET $DOTNET_CHANNEL SDK version could not be read from $DOTNET_FEED."
  _s_name="dotnet-sdk-$_s_version-$SDK_OS-$SDK_ARCH.tar.gz"
  _s_url="$DOTNET_FEED/Sdk/$_s_version/$_s_name"
  printf 'Downloading %s\n' "$_s_url" >&2
  download "$_s_url" "$TOOLS/$_s_name"
  # Microsoft publishes a SHA-512 file next to every SDK archive, so a broken or altered download is caught before it runs.
  _s_expected=$(download_text "$_s_url.sha512" | head -n 1 | tr -d '\r' | cut -d ' ' -f 1 | tr 'ABCDEF' 'abcdef')
  _s_actual=$(sha_of 512 "$TOOLS/$_s_name")
  if [ "$_s_expected" != "$_s_actual" ]; then
    rm -f "$TOOLS/$_s_name"
    die "The SDK download does not match its SHA-512 checksum. Run the script again."
  fi
  rm -rf "$LOCAL_DOTNET_DIR"
  unpack_tar_gz "$TOOLS/$_s_name" "$LOCAL_DOTNET_DIR"
  rm -f "$TOOLS/$_s_name"
  [ -x "$LOCAL_DOTNET_DIR/dotnet" ] || die "The .NET SDK could not be unpacked into $LOCAL_DOTNET_DIR."
}

# Sets DOTNET to the dotnet command to build with. An installed .NET 10 SDK is used unless the argument is "local",
# which the Android build passes because workloads can only be added to an SDK folder the user may write to.
find_dotnet() {
  DOTNET=""
  if [ "${1:-}" != local ] && command -v dotnet >/dev/null 2>&1 && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
    DOTNET=$(command -v dotnet)
  fi
  if [ -z "$DOTNET" ] && [ ! -x "$LOCAL_DOTNET_DIR/dotnet" ]; then
    install_local_dotnet
  fi
  if [ -z "$DOTNET" ]; then
    DOTNET="$LOCAL_DOTNET_DIR/dotnet"
    # The SDK in .tools is not registered anywhere, so the build tools are told where it is.
    DOTNET_ROOT=$LOCAL_DOTNET_DIR
    PATH="$LOCAL_DOTNET_DIR:$PATH"
    export DOTNET_ROOT PATH
  fi
  # Minimal Linux systems often lack the ICU library. The SDK then runs in invariant mode, which does not change the built program.
  if [ "$HOST_OS" = linux ] && ! ldconfig -p 2>/dev/null | grep -q libicu; then
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
    export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT
  fi
}
