# A dense asymmetric pattern exposes stale cells even after wrapping both VRAM axes.
param([string]$Path, [int]$Size)
$writer = [IO.StreamWriter]::new($Path)
try {
    $writer.Write('{"defs":{"tilesets":[{"uid":1,"relPath":"Resources/mushroom.png","pxWid":32,"pxHei":32,"padding":0,"spacing":0,"tileGridSize":' + $Size + ',"enumTags":[{"enumValueId":"Solid","tileIds":[3]}]}]},"levels":[{"identifier":"World","layerInstances":[{"__identifier":"Ground","__type":"Tiles","__tilesetDefUid":1,"__gridSize":' + $Size + ',"__cWid":200,"__cHei":200,"__pxTotalOffsetX":0,"__pxTotalOffsetY":0,"gridTiles":[')
    $separator = ''
    for ($y=0; $y -lt 200; $y++) {
        for ($x=0; $x -lt 200; $x++) {
            $value = ($x * 7 + $y * 13 + ($x -shr 3) + ($y -shr 4)) % 17
            if ($value -eq 16) { continue }
            $writer.Write(('{0}{{"px":[{1},{2}],"t":{3},"f":{4}}}' -f $separator, ($x*$Size), ($y*$Size), ($value%4), ($value -shr 2)))
            $separator = ','
        }
    }
    $writer.Write(']}]}]}')
} finally { $writer.Dispose() }
