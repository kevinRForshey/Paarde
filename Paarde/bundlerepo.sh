{
  echo "=== TREE ==="
  find . -maxdepth 4 \
    -not -path '*/.*' \
    -not -path './bin*' \
    -not -path './obj*' \
    -not -path './node_modules*' \
    | sort

  echo -e "\n=== README ==="
  [ -f README.md ] && cat README.md

  echo -e "\n=== SOURCE FILES ==="
  find . -type f \
    \( -name '*.cs' -o -name '*.csproj' -o -name '*.sln' -o -name '*.ts' -o -name '*.tsx' -o -name '*.js' -o -name '*.py' -o -name '*.go' -o -name '*.rs' -o -name '*.sh' -o -name '*.json' -o -name '*.yaml' -o -name '*.yml' \) \
    -not -path '*/.*' \
    -not -path '*/bin/*' \
    -not -path '*/obj/*' \
    -not -path '*/node_modules/*' \
    -not -name '*.lock' \
    -not -name 'package-lock.json' \
    | head -n 60 \
    | while read -r f; do
        echo -e "\n--- FILE: $f ---"
        head -n 250 "$f"
      done
} > paarde-bundle.txt && ls -lh "$(pwd)/paarde-bundle.txt"
