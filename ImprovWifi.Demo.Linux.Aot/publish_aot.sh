#!/bin/bash

PROJECT_PATH="./ImprovWifi.Demo.Linux.Aot.csproj"
TARGET_RID="linux-arm"
OUTPUT_DIR="./target"

echo "🚀 开始 Native AOT 发布 (x64 -> ARM32)..."

# 1. 清理
rm -rf "$OUTPUT_DIR"

# 获取 GCC 交叉编译器的具体版本号（通常是 13）
GCC_VER=$(ls /usr/lib/gcc-cross/arm-linux-gnueabihf/ | head -n 1)

# 2. 执行 AOT 发布
# 关键参数解释：
# CppCompilerAndLinker: 使用 clang
# SysRoot: 如果链接报错，可能需要指向 armhf 的库路径
dotnet publish "$PROJECT_PATH" --framework net10.0 -c Release -r $TARGET_RID \
    -p:PublishAot=true \
    -p:PublishTrimmed=true \
    -p:InvariantGlobalization=true \
    -p:CppCompilerAndLinker=clang \
    -p:ObjCopyName=arm-linux-gnueabihf-objcopy \
    -p:LinkerFlavor=lld \
    -p:SysRoot=/ \
    -p:CustomLinkerArgs="--target=armv7-linux-gnueabihf -L/usr/lib/gcc-cross/arm-linux-gnueabihf/$GCC_VER -L/usr/arm-linux-gnueabihf/lib" \
    -o "$OUTPUT_DIR"

if [ $? -ne 0 ]; then
    echo "❌ AOT 发布失败，请检查是否缺少交叉编译库。"
    exit 1
fi