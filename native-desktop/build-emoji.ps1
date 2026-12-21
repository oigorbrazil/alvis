# Cuts the emoji sheet of the npm package emoji-datasource-apple into one picture per emoji, for Emoji.cs.
# The pictures are Apple's and have no licence for distribution: keep the result on the PC, never in Git or in the installer.
param([Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase,System.IO.Compression,System.IO.Compression.FileSystem
$Source=(Resolve-Path -LiteralPath $Source).Path
$sheet=[Windows.Media.Imaging.BitmapFrame]::Create([Uri](Join-Path $Source '64.png'),'None','OnLoad')
$list=[IO.File]::ReadAllText((Join-Path $Source 'emoji.json'))|ConvertFrom-Json
$part="$Output.part"
if(Test-Path -LiteralPath $part){Remove-Item -LiteralPath $part}
$zip=[IO.Compression.ZipFile]::Open($part,'Create')
$count=0
try {
 foreach($emoji in $list){
  $all=@($emoji);if($emoji.skin_variations){$all+=@($emoji.skin_variations.PSObject.Properties|ForEach-Object{$_.Value})}
  foreach($one in $all){
   if(-not $one.has_img_apple){continue}
   $cut=New-Object Windows.Media.Imaging.CroppedBitmap $sheet,(New-Object Windows.Int32Rect ($one.sheet_x*66+1),($one.sheet_y*66+1),64,64)
   $encoder=New-Object Windows.Media.Imaging.PngBitmapEncoder
   $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($cut))
   $bytes=New-Object IO.MemoryStream;$encoder.Save($bytes)
   $to=$zip.CreateEntry($one.unified.ToLowerInvariant()+'.png','NoCompression').Open()
   $bytes.WriteTo($to);$to.Dispose();$count++
  }
 }
} finally {$zip.Dispose()}
Move-Item -LiteralPath $part -Destination $Output -Force
"$count emojis"
