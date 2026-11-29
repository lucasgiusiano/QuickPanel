# Hook PreToolUse del agente orquestador: solo le permite escribir dentro de docs/.
# Claude Code pasa por stdin un JSON con tool_input.file_path. Salir con 0 permite la
# operación; salir con 2 la bloquea y el texto de stderr le llega al agente.
# Ante cualquier error se bloquea (falla cerrado).

$ErrorActionPreference = 'Stop'
try {
    $raw  = [Console]::In.ReadToEnd()
    $data = $raw | ConvertFrom-Json
    $path = $data.tool_input.file_path
    if ([string]::IsNullOrWhiteSpace($path)) { exit 0 }  # herramienta sin ruta: no aplica

    $root = $env:CLAUDE_PROJECT_DIR
    if ([string]::IsNullOrWhiteSpace($root)) { $root = $data.cwd }

    # Rutas relativas se resuelven contra la raíz del proyecto; GetFullPath normaliza
    # barras, '..' y mayúsculas de unidad.
    if (-not [System.IO.Path]::IsPathRooted($path)) { $path = Join-Path $root $path }
    $full = [System.IO.Path]::GetFullPath($path)
    $docs = [System.IO.Path]::GetFullPath((Join-Path $root 'docs')).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar

    if ($full.StartsWith($docs, [System.StringComparison]::OrdinalIgnoreCase)) { exit 0 }

    [Console]::Error.WriteLine("Bloqueado: el orquestador solo puede escribir dentro de docs/. Delegá este cambio al implementador. Ruta: $full")
    exit 2
}
catch {
    [Console]::Error.WriteLine("restrict-to-docs: no se pudo validar la ruta ($($_.Exception.Message)). Bloqueado por seguridad.")
    exit 2
}
