#!/usr/bin/env bash
# 在 Linux 上跑全部场景，几个一起跑，每个场景关在自己的网络里，端口不会撞。
# 用法：Tools/Regression/run-linux.sh [结果文件夹] [同时跑几个，默认 4]
# 需要 .NET 8 SDK 和 python3。有场景失败时返回 1。
set -u
here="$(cd "$(dirname "$0")" && pwd)"
out="${1:-$(mktemp -d)}"
workers="${2:-4}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
[ -z "$(ls -A "$out")" ] || { echo "结果文件夹要是空的：$out"; exit 2; }

dotnet build "$here" -c Release -nologo -clp:ErrorsOnly || exit 2
export dll="$here/bin/Release/net8.0/Regression.dll" out

# 场景不只在 Scenarios 文件夹里，旁边的 Scenarios.cs 也有
grep -ohP '\[Scenario\(\d+, "\K[^"]+' -r "$here" --include='*.cs' --exclude-dir=bin --exclude-dir=obj > "$out/场景.txt"
[ -s "$out/场景.txt" ] || { echo "一个场景都没找到"; exit 2; }

# 新的网络空间里回环网卡是关着的，先打开
cat > "$out/lo.py" <<'PY'
import fcntl, os, socket, struct, sys
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
fcntl.ioctl(s, 0x8914, struct.pack('16sH14s', b'lo', 0x41, b''))
os.execvp(sys.argv[1], sys.argv[1:])
PY

if ! unshare -rn true 2>/dev/null; then
    echo "这台机器不让建独立网络，改成一个一个跑"
    dotnet "$dll" --all "$out/全部"
    exit $?
fi

one() {
    local folder="$out/$1"
    timeout 300 unshare -rn python3 "$out/lo.py" dotnet "$dll" --scene "$folder" "$2" > "$folder.log" 2>&1
    grep -hE '^(通过|失败) ' "$folder.log" || echo "失败 $2 没跑完，看 $folder.log"
}
export -f one
nl -w3 -nrz -s$'\t' "$out/场景.txt" | tr '\n' '\0' |
    xargs -0 -P "$workers" -I{} bash -c 'IFS=$'"'\t'"' read -r id title <<< "$1"; one "$id" "$title"' _ {} | tee "$out/结果.txt"

total=$(wc -l < "$out/场景.txt"); passed=$(grep -c '^通过 ' "$out/结果.txt")
echo "共 $total 个场景，通过 $passed 个。结果在 $out"
[ "$passed" -eq "$total" ]
