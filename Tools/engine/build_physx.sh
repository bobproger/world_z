#!/usr/bin/env bash
# PhysX 5.1.3 (форк FlaxEngine/PhysX-5) без NVIDIA packman: те же ключи CMake, что задаёт Flax.Build (PhysX.cs).
# Использование: build_physx.sh <корень FlaxEngine> <linux|android>
set -euo pipefail
ENGINE=${1:?путь к FlaxEngine}; TARGET=${2:?linux|android}
SRC="$ENGINE/Cache/Intermediate/Deps/PhysX"
[ -d "$SRC/physx" ] || git clone --single-branch --branch flax-master --depth 1 https://github.com/FlaxEngine/PhysX-5.git "$SRC"
export PHYSX_ROOT_DIR="$SRC/physx" PM_CMakeModules_PATH="$SRC/externals/CMakeModules"
export PM_PATHS="$PM_CMakeModules_PATH"
BUILD="$PHYSX_ROOT_DIR/compiler/$TARGET-release"
WARN="-Wno-error=format -Wno-error=unused-but-set-variable -Wno-error=switch-default -Wno-error=invalid-offsetof -Wno-error=unsafe-buffer-usage -Wno-error=unsafe-buffer-usage-in-libc-call -Wno-error=missing-include-dirs -Wno-unknown-warning-option"
ARGS=(-G Ninja --no-warn-unused-cli -DCMAKE_PREFIX_PATH="$PM_PATHS" -DPHYSX_ROOT_DIR="$PHYSX_ROOT_DIR"
  -DPX_OUTPUT_LIB_DIR="$PHYSX_ROOT_DIR" -DPX_OUTPUT_BIN_DIR="$PHYSX_ROOT_DIR" -DPX_BUILDSNIPPETS=FALSE -DPX_BUILDPVDRUNTIME=FALSE
  -DPX_BUILDSAMPLES=FALSE -DPX_BUILDPUBLICSAMPLES=FALSE -DPX_GENERATE_STATIC_LIBRARIES=TRUE -DNV_USE_STATIC_WINCRT=FALSE
  -DNV_USE_DEBUG_WINCRT=FALSE -DPX_FLOAT_POINT_PRECISE_MATH=FALSE -DPX_COPY_EXTERNAL_DLL=OFF -DGPU_LIB_COPIED=1 -DCMAKE_POLICY_VERSION_MINIMUM=3.5 -DCMAKE_BUILD_TYPE=release "-DPHYSX_CXX_FLAGS=$WARN")
if [ "$TARGET" = linux ]; then
  ARGS+=(-DTARGET_BUILD_PLATFORM=linux -DPX_OUTPUT_ARCH=x86 -DCMAKE_C_COMPILER=clang-14 -DCMAKE_CXX_COMPILER=clang++-14 -DCMAKE_INSTALL_PREFIX="$PHYSX_ROOT_DIR/install/linux/PhysX")
  OUT="$ENGINE/Source/Platforms/Linux/Binaries/ThirdParty/x64"; BIN="$PHYSX_ROOT_DIR/bin/linux.clang/release"
else
  : "${ANDROID_NDK:?нужна переменная ANDROID_NDK}"; export ANDROID_NDK_HOME="$ANDROID_NDK" PM_ANDROIDNDK_PATH="$ANDROID_NDK"
  ARGS+=(-DTARGET_BUILD_PLATFORM=android -DPX_OUTPUT_ARCH=arm -DANDROID_ABI=arm64-v8a -DANDROID_NATIVE_API_LEVEL=android-24 -DANDROID_PLATFORM=android-24
    -DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK/build/cmake/android.toolchain.cmake" -DANDROID_STL=c++_shared -DCM_ANDROID_FP=softfp -DANDROID_NDK="$ANDROID_NDK" -DCMAKE_INSTALL_PREFIX="$PHYSX_ROOT_DIR/install/android-24/PhysX")
  OUT="$ENGINE/Source/Platforms/Android/Binaries/ThirdParty/ARM64"; BIN="$PHYSX_ROOT_DIR/bin/android.arm64-v8a/release"
fi
mkdir -p "$BUILD" "$OUT"
cmake -S "$PHYSX_ROOT_DIR/compiler/public" -B "$BUILD" "${ARGS[@]}"
cmake --build "$BUILD" -j "${JOBS:-$(nproc)}"
for l in PhysX PhysXCharacterKinematic PhysXCommon PhysXCooking PhysXExtensions PhysXFoundation PhysXPvdSDK PhysXVehicle PhysXVehicle2; do
  f="$BIN/lib${l}_static_64.a"; [ -f "$f" ] && cp "$f" "$OUT/" && echo "OK $f" || echo "нет $f"
done
