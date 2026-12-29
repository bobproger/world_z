# Цена шейдеров для Mali-G57 без телефона

`shaders.mjs` выгружает из работающей игры все собранные шейдеры, `mali.py` прогоняет их через открытый компилятор Panfrost
(Mesa 24.0.5) для архитектуры Valhall и считает такты на пиксель и на вершину для одного ядра Mali-G57.

```
node tools/perf/shaders.mjs low .cache/mali/low
python3 tools/perf/mali.py .cache/mali/low
```

Это **нижняя граница**: компилятор не знает о промахах кэша текстур, об ожидании памяти и о работе драйвера. Числа годятся,
чтобы сравнивать шейдеры между собой и искать самое дорогое, но не заменяют замер на телефоне («Настройки → Замер скорости»).

## Сборка компилятора

Нужны `glslang-tools`, `meson`, `ninja-build` и исходники Mesa из репозитория Ubuntu:

```
apt-get source mesa=24.0.5-1ubuntu1 && cd mesa-24.0.5
cp …/tools/perf/malicost.c src/panfrost/compiler/cmdline.c      # вход — SPIR-V, выход — статистика по блокам ядра
meson setup b -Dtools=panfrost -Dgallium-drivers= -Dvulkan-drivers= -Dplatforms= -Dglx=disabled -Degl=disabled -Dgbm=disabled \
  -Dopengl=false -Dgles1=disabled -Dgles2=disabled -Dllvm=disabled -Dshared-glapi=disabled
ninja -C b src/panfrost/bifrost_compiler
```

В `src/panfrost/compiler/meson.build` к зависимостям `bifrost_compiler` добавляется `idep_vtn` (чтение SPIR-V), а каталог
`src/panfrost/tools` из сборки исключается: ему нужны части Mesa, которые здесь выключены. Путь к программе задаёт `MALICOST`.
