# Pet do Alvis

Abra `Alvis.blend` no Blender para editar o personagem. A câmera enquadra um quadrado de 4,6 unidades. Os quadros de 1 a 9 mostram a elevação da pata. A cena inicial exibe o modelo sem acessórios. Óculos, fones e broche estão ocultos para renderização e na janela de visualização.

## Gerar os recursos no Windows

Na raiz de Alvis, execute o comando abaixo no PowerShell com Blender 5.3 instalado.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe' -b --factory-startup -t 6 --python-exit-code 1 -P art/alvis-pet/build.py
```

O script recria a cena do zero em `dist/pet/Alvis.blend`, grava `dist/pet/preview.png` e substitui os 14 PNGs em `native-desktop/Pet/`. Alterações feitas manualmente na cena precisam ser reproduzidas no script para as próximas exportações.

O Alvis monta as camadas em `native-desktop/PetView.cs`. A pelagem recebe a cor escolhida pelo usuário. Uma pata é espelhada para permitir movimentos independentes. Olhos, bochechas e boca são desenhados pelo WPF durante a animação. O executável funciona sem Blender instalado.
