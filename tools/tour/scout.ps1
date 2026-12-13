# Cuts Scout's sheets (docs/tour/art) into the frames the tour plays (docs/tour/scout), M39 step 1.
#
#   pwsh tools/tour/scout.ps1                 every sheet
#   pwsh tools/tour/scout.ps1 -Only run,point  some of them
#
# Each sheet is split into its poses by connected shapes (left to right), its white ground cleared, and each pose written
# as scout-<name>.png, 200 px high, all of a sheet the same size. Within a row every pose keeps the row's ground line, so a
# jump stays in the air. A sheet that draws a ground line has it whitened first (EraseLine). Made from the mock-up's
# D:\dogai-b-data\m39\dog\split.ps1 (M39's planning, 2026-12-12); the sheets are Leonardo's (Nano Banana Pro and 2).
# design.jpg is the design sheet the poses were drawn from; design-try-1 and -2 are two earlier tries, kept for the record.
param([string[]]$Only = @(), [string]$Art, [string]$OutDir)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $Art) { $Art = Join-Path $repo 'docs\tour\art' }
if (-not $OutDir) { $OutDir = Join-Path $repo 'docs\tour\scout' }
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
# Each sheet, its poses in order (row by row), its rows, and whether it draws a ground line.
$sheets = [ordered]@{
    walk  = @{ Names = 'w0 w1 w2 w3 w4 w5 w6 w7 w8 w9'; Rows = 2 }
    run   = @{ Names = 'r0 r1 r2 r3 r4 r5 r6 r7'; Rows = 2 }
    poses = @{ Names = 'sit smile tilt wave sleep' }
    acts  = @{ Names = 'crouch jump land bow bark' }
    point = @{ Names = 'point pointup stand peek rest'; EraseLine = $true }
}
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Linq;
public static class Sp {
  public static void Clear(byte[] px, int w, int h) {
    var seen = new bool[w*h]; var q = new Queue<int>();
    for (int x=0;x<w;x++){ q.Enqueue(x); q.Enqueue((h-1)*w+x); }
    for (int y=0;y<h;y++){ q.Enqueue(y*w); q.Enqueue(y*w+w-1); }
    while (q.Count>0) { int p=q.Dequeue(); if (seen[p]) continue; int i=p*4;
      int l=Math.Min(px[i],Math.Min(px[i+1],px[i+2])); if (l < 200) continue; seen[p]=true;
      int x=p%w, y=p/w; if(x>0)q.Enqueue(p-1); if(x<w-1)q.Enqueue(p+1); if(y>0)q.Enqueue(p-w); if(y<h-1)q.Enqueue(p+w); }
    for (int p=0;p<w*h;p++) if (seen[p]) { int i=p*4; int l=Math.Min(px[i],Math.Min(px[i+1],px[i+2]));
      px[i+3]=(byte)(l>=245?0:(int)(255*(245-l)/45.0)); }
  }
  // whitens rows that are mostly dark (a drawn ground line), and a row each side
  public static void EraseLine(byte[] px, int w, int h) {
    for (int y=0;y<h;y++){ int n=0; for(int x=0;x<w;x++){int i=(y*w+x)*4; if(Math.Max(px[i],Math.Max(px[i+1],px[i+2]))<140)n++;}
      if (n>w/2) for(int yy=Math.Max(0,y-2);yy<=Math.Min(h-1,y+2);yy++) for(int x=0;x<w;x++){int i=(yy*w+x)*4; px[i]=px[i+1]=px[i+2]=255;} }
  }
  public static int[] Label;
  // components of alpha>20 with at least minArea pixels: x0,y0,x1,y1 per component, sorted by row then x
  public static int[] Parts(byte[] px, int w, int h, int minArea, int rows) {
    Label = new int[w*h]; var boxes = new List<int[]>(); int id=0; var q=new Queue<int>();
    for (int s=0;s<w*h;s++) { if (Label[s]!=0 || px[s*4+3]<=20) continue; id++; int x0=w,y0=h,x1=0,y1=0,n=0; q.Enqueue(s); Label[s]=id;
      while(q.Count>0){int p=q.Dequeue(); n++; int x=p%w,y=p/w; if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y;
        foreach(int t in new[]{x>0?p-1:-1, x<w-1?p+1:-1, y>0?p-w:-1, y<h-1?p+w:-1}) if(t>=0&&Label[t]==0&&px[t*4+3]>20){Label[t]=id;q.Enqueue(t);} }
      if (n>=minArea) boxes.Add(new[]{x0,y0,x1,y1,id}); }
    int rh = h/rows;
    var o = boxes.OrderBy(b => ((b[1]+b[3])/2)/rh).ThenBy(b => b[0]).SelectMany(b => b).ToArray();
    return o;
  }
  // the component's own pixels (plus faint edge pixels next to it) in a cw x ch frame, its box placed at (ox,oy)
  public static byte[] Extract(byte[] px, int w, int h, int id, int x0, int y0, int x1, int y1, int cw, int ch, int ox, int oy) {
    var f = new byte[cw*ch*4];
    for (int y=Math.Max(0,y0-2); y<=Math.Min(h-1,y1+2); y++) for (int x=Math.Max(0,x0-2); x<=Math.Min(w-1,x1+2); x++) {
      int p=y*w+x; bool mine = Label[p]==id;
      if (!mine && px[p*4+3]>0 && Label[p]==0) { for (int dy=-2;dy<=2&&!mine;dy++) for (int dx=-2;dx<=2&&!mine;dx++){int xx=x+dx,yy=y+dy; if(xx>=0&&yy>=0&&xx<w&&yy<h&&Label[yy*w+xx]==id) mine=true;} }
      if (!mine) continue; int fx=x-x0+ox, fy=y-y0+oy; if (fx<0||fy<0||fx>=cw||fy>=ch) continue;
      Buffer.BlockCopy(px, p*4, f, (fy*cw+fx)*4, 4); }
    return f;
  }
}
'@

function Split-Sheet([string]$Src, [string]$OutDir, [string]$Names, [int]$FrameH = 200, [int]$Pad = 14, [int]$Rows = 1, [switch]$EraseLine) {
    $pf = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    $img = [System.Drawing.Bitmap]::FromFile($Src)
    $b = $img.Clone((New-Object System.Drawing.Rectangle 0,0,$img.Width,$img.Height), $pf)
    $w = $b.Width; $h = $b.Height
    $d = $b.LockBits((New-Object System.Drawing.Rectangle 0,0,$w,$h), 'ReadWrite', $pf)
    $px = New-Object byte[] ($d.Stride * $h); [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $px, 0, $px.Length); $b.UnlockBits($d)
    if ($EraseLine) { [Sp]::EraseLine($px, $w, $h) }
    [Sp]::Clear($px, $w, $h)
    $parts = [Sp]::Parts($px, $w, $h, 4000, $Rows)
    $poseList = $Names -split '[+;, ]+'
    $count = $parts.Length / 5
    if ($count -ne $poseList.Count) { throw "found $count poses, expected $($poseList.Count)" }
    # row ground lines and the shared frame size
    $rh = $h / $Rows; $ground = @{}; $maxW = 0; $maxUp = 0
    for ($i=0; $i -lt $count; $i++) { $x0,$y0,$x1,$y1 = $parts[(5*$i)..(5*$i+3)]; $r=[math]::Floor((($y0+$y1)/2)/$rh); if (-not $ground.ContainsKey($r) -or $y1 -gt $ground[$r]) { $ground[$r]=$y1 } ; if ($x1-$x0 -gt $maxW) { $maxW=$x1-$x0 } }
    for ($i=0; $i -lt $count; $i++) { $x0,$y0,$x1,$y1 = $parts[(5*$i)..(5*$i+3)]; $r=[math]::Floor((($y0+$y1)/2)/$rh); $up=$ground[$r]-$y0; if ($up -gt $maxUp) { $maxUp=$up } }
    $cw = $maxW + 2*$Pad; $ch = $maxUp + 2*$Pad
    $fw = [int]([math]::Round($cw * $FrameH / $ch))
    for ($i=0; $i -lt $count; $i++) {
      $x0,$y0,$x1,$y1,$id = $parts[(5*$i)..(5*$i+4)]; $r=[math]::Floor((($y0+$y1)/2)/$rh)
      $ox = [int](($cw - ($x1-$x0)) / 2); $oy = [int]($ch - $Pad - ($ground[$r] - $y0))
      $fb = [Sp]::Extract($px, $w, $h, $id, $x0, $y0, $x1, $y1, $cw, $ch, $ox, $oy)
      $big = New-Object System.Drawing.Bitmap $cw, $ch, $pf
      $bd = $big.LockBits((New-Object System.Drawing.Rectangle 0,0,$cw,$ch), 'WriteOnly', $pf); [System.Runtime.InteropServices.Marshal]::Copy($fb, 0, $bd.Scan0, $fb.Length); $big.UnlockBits($bd)
      $f = New-Object System.Drawing.Bitmap $fw, $FrameH, $pf
      $g = [System.Drawing.Graphics]::FromImage($f); $g.InterpolationMode='HighQualityBicubic'; $g.PixelOffsetMode='HighQuality'
      $g.DrawImage($big, 0, 0, $fw, $FrameH); $g.Dispose(); $big.Dispose()
      $out = Join-Path $OutDir ("scout-" + $poseList[$i] + ".png"); $f.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $f.Dispose()
      "$out ${fw}x$FrameH"
    }
    $b.Dispose(); $img.Dispose()
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
foreach ($name in $sheets.Keys) {
    if ($Only.Count -and $name -notin $Only) { continue }
    $s = $sheets[$name]
    Split-Sheet -Src (Join-Path $Art "$name.jpg") -OutDir $OutDir -Names $s.Names -Rows ($s.Rows ?? 1) -EraseLine:([bool]$s.EraseLine)
}
