#!/bin/sh
# Builds the Android version of DC++ Avalonia as an APK without an IDE, on Linux or macOS.
# build-android.sh in the repository root starts this script. It is plain POSIX sh.
# Everything it needs is downloaded into .tools: the .NET SDK with its Android workload, a Java JDK and the Android SDK.
# The APK is meant for tablets. It shows the same layout as the desktop version, and phones show it smaller through the interface size.
# Run it without options for questions, or pass --arch and --yes for unattended builds. --yes also accepts the Android SDK license.
set -eu

SCRIPT_DIR=$(cd "$(dirname "$0")" && pwd)
# On Windows, common.sh starts this .bat script instead of continuing.
WINDOWS_SCRIPT=build-android.bat
. "$SCRIPT_DIR/common.sh"

ANDROID_ARCH=""
JDK_DIR="$TOOLS/jdk-$SDK_OS-$SDK_ARCH"
ANDROID_SDK_DIR="$TOOLS/android-sdk"
LICENSE_MARKER="$ANDROID_SDK_DIR/.license-accepted"
KEYSTORE=${DCAVALONIA_ANDROID_KEYSTORE:-$TOOLS/android-signing/dcavalonia.keystore}
KEY_ALIAS=${DCAVALONIA_ANDROID_KEY_ALIAS:-dcavalonia}
# The password reaches keytool and the build through the environment, so it does not show in the process list.
DCAVALONIA_ANDROID_PASS=${DCAVALONIA_ANDROID_PASS:-dcavalonia}
export DCAVALONIA_ANDROID_PASS

usage() {
  cat <<EOF
Usage: $(basename "$0") [--arch arm64|arm|x64|all] [--yes]

  arm64  nearly every tablet and phone from 2017 on
  arm    older 32-bit tablets
  x64    emulators and Chromebooks
  all    one larger APK for every device

Without options the script asks.
--yes downloads missing tools without asking and accepts the Android SDK license.
EOF
}

while [ $# -gt 0 ]; do
  case $1 in
    --arch)
      [ $# -ge 2 ] || die "--arch needs a value."
      ANDROID_ARCH=$2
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

note "This builds the Android app of $APP_NAME $VERSION. It is meant for tablets and shows the same layout as the desktop version."
printf '%s\n' "Phones can run it too: make the interface smaller in Local client settings, Size." >&2

# 1. Devices. Nearly every tablet since 2017 uses arm64, emulators and Chromebooks use x64.
if [ -z "$ANDROID_ARCH" ]; then
  printf '\n  arm64  nearly every tablet and phone from 2017 on\n  arm    older 32-bit tablets\n  x64    emulators and Chromebooks\n  all    one larger APK for every device\n' >&2
  ANDROID_ARCH=$(choose "Which Android devices is the APK for?" arm64 arm64 arm x64 all)
fi
case $ANDROID_ARCH in
  arm64) RIDS="android-arm64" ;;
  arm) RIDS="android-arm" ;;
  x64) RIDS="android-x64" ;;
  all) RIDS="android-arm64,android-arm,android-x64" ;;
  *) die "Unknown device type: $ANDROID_ARCH. Choose arm64, arm, x64 or all." ;;
esac

# 2. .NET SDK with the Android workload. Workloads can only be added to an SDK the user may write to, so the SDK in .tools is used.
find_dotnet local
# The pack of the Android build tools shows whether the workload is in this SDK folder.
case $HOST_OS in
  macos) ANDROID_PACK="Microsoft.Android.Sdk.Darwin" ;;
  *) ANDROID_PACK="Microsoft.Android.Sdk.Linux" ;;
esac
if [ ! -d "$LOCAL_DOTNET_DIR/packs/$ANDROID_PACK" ]; then
  note "The Android workload of .NET is missing. It is downloaded into $LOCAL_DOTNET_DIR (about 1.5 GB to download, 3.5 GB on disk)."
  confirm "Download the Android workload now?" || die "The APK cannot be built without the Android workload."
  "$DOTNET" workload install android
fi

# 3. Java JDK. A JDK named by JAVA_HOME is used, otherwise the Microsoft Build of OpenJDK 21 is downloaded into .tools.
if [ -n "${JAVA_HOME:-}" ] && [ -x "$JAVA_HOME/bin/keytool" ]; then
  JDK_DIR=$JAVA_HOME
fi
if [ ! -x "$JDK_DIR/bin/keytool" ]; then
  case $SDK_OS in
    osx) JDK_OS=macos ;;
    linux) JDK_OS=linux ;;
    *) die "Microsoft offers no JDK for this system. Install a JDK 17 or 21, set JAVA_HOME to it and run the script again." ;;
  esac
  case $SDK_ARCH in
    arm64) JDK_ARCH=aarch64 ;;
    *) JDK_ARCH=x64 ;;
  esac
  JDK_URL="https://aka.ms/download-jdk/microsoft-jdk-21-$JDK_OS-$JDK_ARCH.tar.gz"
  note "The Android build needs a Java JDK. The Microsoft Build of OpenJDK 21 can be downloaded into $JDK_DIR (about 200 MB)."
  confirm "Download the JDK now?" || die "The APK cannot be built without a Java JDK."
  mkdir -p "$TOOLS"
  printf 'Downloading %s\n' "$JDK_URL" >&2
  download "$JDK_URL" "$TOOLS/jdk.tar.gz"
  # Microsoft publishes a SHA-256 file next to every JDK archive, so a broken or altered download is caught before it runs.
  JDK_EXPECTED=$(download_text "$JDK_URL.sha256sum.txt" | head -n 1 | tr -d '\r' | cut -d ' ' -f 1 | tr 'ABCDEF' 'abcdef')
  JDK_ACTUAL=$(sha_of 256 "$TOOLS/jdk.tar.gz")
  if [ "$JDK_EXPECTED" != "$JDK_ACTUAL" ]; then
    rm -f "$TOOLS/jdk.tar.gz"
    die "The JDK download does not match its SHA-256 checksum. Run the script again."
  fi
  rm -rf "$TOOLS/jdk-unpack" "$JDK_DIR"
  unpack_tar_gz "$TOOLS/jdk.tar.gz" "$TOOLS/jdk-unpack"
  for JDK_INNER in "$TOOLS"/jdk-unpack/*; do
    break
  done
  # The macOS JDK is a bundle with the JDK itself in Contents/Home.
  if [ -d "$JDK_INNER/Contents/Home" ]; then
    JDK_INNER="$JDK_INNER/Contents/Home"
  fi
  mv "$JDK_INNER" "$JDK_DIR"
  rm -rf "$TOOLS/jdk-unpack" "$TOOLS/jdk.tar.gz"
  [ -x "$JDK_DIR/bin/keytool" ] || die "The JDK could not be unpacked into $JDK_DIR."
fi

# 4. Android SDK. Google publishes it under its own license, which the user accepts once.
if [ ! -f "$LICENSE_MARKER" ]; then
  note "The Android SDK is published by Google under the Android Software Development Kit License Agreement:"
  printf '  https://developer.android.com/studio/terms\nThe build needs it. It is downloaded into %s (about 1 GB).\n' "$ANDROID_SDK_DIR" >&2
  if [ "$ASSUME_YES" != 1 ]; then
    printf 'Do you accept this license and want to download the Android SDK now? [y/N]: ' >&2
    read -r LICENSE_ANSWER || LICENSE_ANSWER=""
    case $LICENSE_ANSWER in
      y|Y|yes|Yes|YES) ;;
      *) die "The APK cannot be built without the Android SDK, so the build stops here." ;;
    esac
  fi
fi
note "Checking the Android SDK in $ANDROID_SDK_DIR"
"$DOTNET" build "$APP_PROJECT" -t:InstallAndroidDependencies -f net10.0-android -p:EnableAndroid=true \
  "-p:AndroidSdkDirectory=$ANDROID_SDK_DIR" "-p:JavaSdkDirectory=$JDK_DIR" -p:AcceptAndroidSdkLicenses=True --disable-build-servers -v:minimal
mkdir -p "$ANDROID_SDK_DIR"
: > "$LICENSE_MARKER"

# 5. Signing key. Android only installs signed apps, and an update must carry the same key as the installed app.
if [ ! -f "$KEYSTORE" ]; then
  note "Creating the signing key $KEYSTORE. Keep it: an app built with another key cannot update the installed one."
  mkdir -p "$(dirname "$KEYSTORE")"
  "$JDK_DIR/bin/keytool" -genkeypair -noprompt -keystore "$KEYSTORE" -alias "$KEY_ALIAS" -keyalg RSA -keysize 2048 -validity 10000 \
    -storepass:env DCAVALONIA_ANDROID_PASS -keypass:env DCAVALONIA_ANDROID_PASS -dname "CN=DcAvalonia local build"
fi

# 6. APK
OUT_NAME="dcpp-avalonia-$VERSION-android-$ANDROID_ARCH"
PUBLISH_DIR="$DIST/.publish/$OUT_NAME"
note "Building $APP_NAME $VERSION for Android ($RIDS)"
rm -rf "$PUBLISH_DIR"
mkdir -p "$DIST"
# The devices go in a property of the app project only. RuntimeIdentifiers on the command line would reach the core project too.
"$DOTNET" publish "$APP_PROJECT" -c Release -f net10.0-android -p:EnableAndroid=true \
  "-p:AndroidSdkDirectory=$ANDROID_SDK_DIR" "-p:JavaSdkDirectory=$JDK_DIR" "-p:DcAndroidAbis=$RIDS" \
  -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$KEYSTORE" "-p:AndroidSigningKeyAlias=$KEY_ALIAS" \
  "-p:AndroidSigningKeyPass=env:DCAVALONIA_ANDROID_PASS" "-p:AndroidSigningStorePass=env:DCAVALONIA_ANDROID_PASS" \
  --disable-build-servers -o "$PUBLISH_DIR"
APK=""
for CANDIDATE in "$PUBLISH_DIR"/*-Signed.apk; do
  if [ -f "$CANDIDATE" ]; then
    APK=$CANDIDATE
    break
  fi
done
[ -n "$APK" ] || die "The build finished without a signed APK in $PUBLISH_DIR."
cp "$APK" "$DIST/$OUT_NAME.apk"
write_checksum "$DIST/$OUT_NAME.apk"

printf '\nCopy the APK to the tablet and open it there. Android asks once to allow installs from the app that opens it.\n'
printf 'Done. The build is in %s\n' "$DIST/$OUT_NAME.apk"
