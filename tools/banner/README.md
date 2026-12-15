# Moving banner templates

RpgPug can put the banner picture on a 3D card that moves on the HOME Menu's top screen
(**Motion: Sway / Spin** in the window, `--banner-motion` on the command line). Each motion is a
template: a CGFX scene in `src/RpgPug.Core/Build/Banners/<motion>.cgfx` plus a `.json`
that says where the picture sits in it and lists the animation's keyframes, which the window's
preview replays. A build only swaps the 256 × 128 picture into the template
(`BannerTemplate.cs`) and hands the result to `bannertool makebanner -ci`.

`make_templates.py` makes the templates. It needs a checkout of
[pycgfx](https://github.com/skyfloogle/pycgfx) (MIT) and its libraries `gltflib` and `pillow`:

    pip install gltflib pillow
    python make_templates.py <path to pycgfx>

Run it again only when the card or a motion changes, and commit the new `.cgfx` and `.json` files.
The script's docstring explains the choices made for real hardware (one rigid bone, no skinning,
unlit RGB8 picture, Euler rotation curves written directly).
