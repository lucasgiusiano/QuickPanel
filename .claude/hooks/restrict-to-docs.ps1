# Hook PreToolUse del agente orquestador: solo le permite escribir dentro de docs/.
# Claude Code pasa por stdin un JSON con tool_input.file_path. Salir con 0 permite la
# operación; salir con 2 la bloquea y el texto de stderr le llega al agente.
# Ante cualquier error se bloquea (falla cerrado).

$ErrorActionPreference = 'Stop'
# PowerShell 5 no lee stdin en UTF-8: sin esto, rutas con tildes ("Programación") llegan rotas.
[Console]::InputEncoding  = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
try {
    $raw  = [Console]::In.ReadToEnd()
    $data = $raw | ConvertFrom-Json

    # El hook vive en el frontmatter del orquestador, pero se aplica a toda la sesión.
    # Cuando la llamada viene de un subagente (implementador, revisor), el JSON trae
    # agent_type: a esos no se los restringe.
    if ($data.agent_type -and $data.agent_type -ne 'orquestador') { exit 0 }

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