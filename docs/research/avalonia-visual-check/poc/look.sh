#!/usr/bin/env bash
# Throwaway helper from the #18 spike: the three ways an agent can look at the app.
#   look.sh snapshot out.png [--scale 2]   headless Skia render of MainWindow with DesignData (no display)
#   look.sh xvfb out.png [none|gl|sw]      run the real app under Xvfb and screenshot it
#   look.sh previewer out.png              standalone XAML previewer (d:DataContext), one frame
# Video: VISUALCHECK_VIDEO=/path/to/file.mp4; mode via VISUALCHECK_VIDEO_MODE=gl|sw.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
app=$here/App/bin/Debug/net10.0
dotnet build -v q "$here/App" >/dev/null
cmd=$1 out=$(realpath -m "$2"); shift 2
case $cmd in
  snapshot) dotnet "$app/VisualCheck.App.dll" --snapshot "$out" "$@" ;;
  xvfb)
    mode=${1:-none}
    Xvfb :97 -screen 0 1300x740x24 & xpid=$!; sleep 1
    # llvmpipe is blacklisted for GLX, so force EGL or OpenGlControlBase never initializes.
    DISPLAY=:97 VISUALCHECK_X11_GL=egl VISUALCHECK_VIDEO_MODE=$mode dotnet "$app/VisualCheck.App.dll" & apid=$!
    sleep 8; DISPLAY=:97 import -window root "$out"
    kill $apid $xpid; echo "wrote $out" ;;
  previewer)
    host=$HOME/.nuget/packages/avalonia/12.2.1/tools/net10.0/designer/Avalonia.Designer.HostApp.dll
    dotnet exec --runtimeconfig "$app/VisualCheck.App.runtimeconfig.json" --depsfile "$app/VisualCheck.App.deps.json" \
      "$host" --transport "file://$here/App/MainWindow.axaml" --method html --html-url http://127.0.0.1:8090 \
      "$app/VisualCheck.App.dll" >/dev/null & ppid=$!
    sleep 6; python3 -I "$here/previewer-grab.py" http://127.0.0.1:8090 "$out"; kill $ppid ;;
  *) echo "unknown command $cmd" >&2; exit 2 ;;
esac
