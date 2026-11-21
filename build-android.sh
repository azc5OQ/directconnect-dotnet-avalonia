#!/bin/sh
# Builds the Android app of DC++ Avalonia as an APK on Linux or macOS, without Android Studio.
# It downloads the .NET SDK with the Android workload, a Java JDK and the Android SDK into .tools, then builds.
# The APK is meant for tablets and shows the desktop layout. Phones show it smaller through the interface size.
# The build scripts are plain POSIX sh. Unattended use: sh build-android.sh --arch arm64 --yes (--yes also accepts the Android SDK license)
exec sh "$(dirname "$0")/build/build-android.sh" "$@"
