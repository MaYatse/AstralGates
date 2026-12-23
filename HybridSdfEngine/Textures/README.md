# Процедурные текстуры

Чтобы посмотреть 12 образцов в окне LXUI, выполните из корня решения

```powershell
dotnet run -c Release --project AstralGates -- --textures
```

[Галерея](../../AstralGates/TextureGallery.cs) вычисляет цвет в центре каждого пикселя по UV.
В ней можно посмотреть конкретные настройки масштаба, палитры и шума для каждого образца.

## Как подключить к материалу

Все наследники [ProceduralTexture](ProceduralTexture.cs) реализуют два интерфейса.
`ITexture<Vector3>` даёт линейный RGB для альбедо и излучения, `ITexture<float>` даёт
число от 0 до 1 для маски, шероховатости и металличности. При прямом вызове
`Sample(context)` возвращает цвет, а `SampleFactor(context)` — число.

```csharp
using System.Numerics;
using HybridSdfEngine.Materials;
using HybridSdfEngine.Textures;

var noise = new NoiseTexture(scale: 3, octaves: 4, seed: 42);
var stone = new ColorRampTexture(noise,
    (0f, new Vector3(0.03f, 0.04f, 0.06f)),
    (0.6f, new Vector3(0.28f, 0.32f, 0.37f)),
    (1f, new Vector3(0.91f, 0.87f, 0.8f)));

var material = new PbrMaterial(stone) { Roughness = noise };
var glow = new DiffuseMaterial(Vector3.Zero) { Emission = new MagicTexture() };
```

`ColorRampTexture` линейно интерполирует цвета между соседними точками. Нужно
как минимум две позиции в строго возрастающем порядке в диапазоне [0, 1].
За границами шкалы берётся ближайший крайний цвет. Для двух цветов можно
использовать `new ColorRampTexture(noise, Vector3.Zero, Vector3.One)`.

`MixTexture` смешивает два источника RGB. При маске 0 или 1 вычисляется
только выбранный источник. Например, можно сделать кирпичи из мрамора и
отдельно задать цвет швов.

```csharp
var seams = new ConstantTexture<Vector3>(new Vector3(0.06f));
var bricks = new BrickTexture(scale: 4, mortarWidth: 0.03f);
var marble = new MarbleTexture(scale: 2, seed: 7, space: TextureSpace.UV);
var wall = new DiffuseMaterial(new MixTexture(seams, marble, bricks));
```

## Выбор рисунка

| Текстура | Рисунок и параметры | Скалярный выход |
|---|---|---|
| [NoiseTexture](NoiseTexture.cs) | Градиентный шум в несколько октав. `turbulence` берёт модуль шума каждой октавы | Интенсивность |
| [WhiteNoiseTexture](WhiteNoiseTexture.cs) | Независимый цвет каждой клетки регулярной сетки | Случайное значение клетки |
| [MusgraveTexture](MusgraveTexture.cs) | Мультифрактальный шум с гребнями. Крупные формы управляют мелкими деталями | Высота |
| [VoronoiTexture](VoronoiTexture.cs) | Ячейки с центрами от регулярных (`jitter: 0`) до случайных (`jitter: 1`) | Расстояние, разность расстояний либо значение ячейки |
| [MagicTexture](MagicTexture.cs) | Цветные волны с взаимным искажением каналов. `depth` от 0 до 12 задаёт число итераций | Среднее по RGB |
| [GaborTexture](GaborTexture.cs) | Направленные волны в плоскости XY. `angle` в радианах, `spread` от 0 до 1, 0 < `frequency` ≤ 1024 | Интенсивность |
| [GradientTexture](GradientTexture.cs) | Линейный, сглаженный, квадратичный, диагональный, угловой (`Radial`) или сферический градиент. `repeat` включает повтор | Значение градиента |
| [WaveTexture](WaveTexture.cs) | Полосы вдоль X, Y, Z, кольца в XY или сферы. Синус, пила или треугольник. `phase` в долях периода | Значение волны |
| [BrickTexture](BrickTexture.cs) | Кладка 2∶1 в XY. `mortarWidth` задаёт толщину шва в долях длины кирпича, `stagger` сдвигает нечётные ряды | 1 на кирпиче, 0 в шве |
| [WoodTexture](WoodTexture.cs) | Годичные кольца вокруг оси Z с искажением и волокнами | Яркость узора |
| [MarbleTexture](MarbleTexture.cs) | Мрамор с прожилками. `distortion` задаёт величину искривления | 0 в тёмных прожилках, до 1 на светлых участках |
| [`CheckerTexture<T>`](CheckerTexture.cs) | Чередование двух значений с частотой `frequency` по осям | Для маски используйте `CheckerTexture<float>` |

У Voronoi режимы `F1` и `F2` дают расстояния до ближайшего и второго по близости центра
в единицах размера клетки. `F2MinusF1` даёт разность этих расстояний, которая обращается
в ноль на границе. Это удобная маска для швов переменной толщины. Значения выше 1
ограничиваются единицей. В режиме `Cell` вся ячейка получает один цвет и одно число.

[WeaveTexture](WeaveTexture.cs) чередует продольные и поперечные нити на UV-сетке.
В [стандартном материале ткани](../Materials/StandardMaterials.cs) одна и та же
карта управляет цветом и рельефом. В галерее материалов ткань можно рассмотреть
командой `dotnet run -c Release --project AstralGates -- --materials Fabric`.

[BumpTexture](BumpTexture.cs) превращает скалярный выход `ProceduralTexture` в
карту нормалей для `NormalMap`. Пространство координат и масштаб берутся из источника.
Параметр `strength` меняет наклон нормали. При нуле поверхность остаётся гладкой.
Каждый вызов вычисляет высоту в основной точке и в двух соседних.

## Координаты и стоимость на CPU

- Точка выборки равна `(координаты + Offset) * Scale`. Чем больше положительный
  `scale`, тем мельче детали. Для колец с центром в середине UV-квадрата задайте
  `new WaveTexture(pattern: WavePattern.Rings, space: TextureSpace.UV) { Offset = new(-0.5f, -0.5f, 0) }`.
- `TextureSpace.Local` привязывает рисунок к объекту. `World` позволяет совместить
  узор на разных объектах. `UV` использует координаты поверхности в плоскости XY.
  По умолчанию Brick, Gradient, Gabor и Weave используют UV, остальные генераторы — Local.
  Voronoi строит двумерные ячейки для UV и объёмные для Local и World.
  Для [трипланарной проекции](TriplanarTexture.cs) назначьте источнику `space: TextureSpace.UV`.
- Параметр `seed` фиксирует случайную часть рисунка. Один экземпляр текстуры можно
  читать из нескольких потоков. Каждое обращение к слоту материала заново вычисляет
  значение, даже когда один генератор подключён к нескольким слотам.
- Для Noise и Musgrave доступно от 1 до 12 октав. Каждая следующая октава удваивает
  частоту, а `persistence` от 0 до 1 задаёт множитель амплитуды. Для предпросмотра
  начните с 2–3 октав. Мелкие узоры при точечной выборке могут мерцать вдали.
  Уменьшите масштаб или число октав, если детали становятся меньше пикселя.

Пример совместного расчёта цвета, шероховатости и рельефа есть в
[материале фольги](../Materials/MetalFoilMaterial.cs). Шар из демосцены с этим
материалом можно рассмотреть через `dotnet run -c Release --project AstralGates -- --gold`.

Другие источники и правила работы с картами описаны в [материалах](../Materials/README.md).
