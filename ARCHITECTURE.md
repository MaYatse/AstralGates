# Архитектура AstralGates

| Проект | Ответственность |
|---|---|
| [HybridSdfEngine](HybridSdfEngine/HybridSdfEngine.csproj) | Цикл игры, время, контракты ввода и вывода, сцена, трассировка, качество, статистика, холст, RGBA и экспорт GIF |
| [HybridSdfEngine.Terminal](HybridSdfEngine.Terminal/HybridSdfEngine.Terminal.csproj) | Адаптеры SharpHook, ANSI и обработка Ctrl+C |
| [AstralGates](AstralGates/AstralGatesGame.cs) | Игровая сцена, анимация, управление камерой, меню, интерфейс, окно LXUI и параметры экспорта |
| [EngineChecks](EngineChecks/ProbeGame.cs) | Самостоятельная игра для проверки публичного API. Единственная ссылка на проект ведёт в ядро |
| [Checks](Checks/README.md) | Проверки AstralGates, регрессии рендера и замеры производительности |

Ядро не зависит от AstralGates, SharpHook и LXUI. Для загрузки изображений используется
StbImageSharp. Внешний FFmpeg запускается только при создании `GifWriter`.

## Запуск и проверка

Из корня решения с .NET 10 выполните нужную команду.

```powershell
dotnet run -c Release --project AstralGates
dotnet run -c Release --project AstralGates -- --lxui
dotnet run -c Release --project AstralGates -- --textures
dotnet run -c Release --project AstralGates -- --materials
dotnet run -c Release --project AstralGates -- --materials FrostedGlass
dotnet run -c Release --project AstralGates -- --gold
dotnet run -c Release --project AstralGates -- --relay
dotnet run -c Release --project AstralGates -- --relay --steps
dotnet run -c Release --project AstralGates -- --lxui 1280 720
dotnet run -c Release --project AstralGates -- --lxui-live 320 180
dotnet run -c Release --project AstralGates -- --console --tiles --buffered --palette=shadows
dotnet run -c Release --project AstralGates -- --console --depth
dotnet run -c Release --project AstralGates -- --console --ambient
dotnet run -c Release --project AstralGates -- --console --ao-half
dotnet run -c Release --project AstralGates -- --help
dotnet run -c Release --project EngineChecks
dotnet run -c Release --project Checks
dotnet run -c Release --project Checks -- --bench
dotnet run -c Release --project Checks -- --compare
dotnet run -c Release --project Checks -- --frames
dotnet run -c Release --project Checks -- --terminal
dotnet run -c Release --project Checks -- --colors
dotnet run -c Release --project Checks -- --lxui
```

Без аргументов или с `--console` приложение запускает интерактивную сцену в терминале.
Дополнительно можно указать один профиль консоли. `--depth` показывает глубину
первого попадания. У стандартной карты окружения пола в стартовой сцене нет
рассеянного света. Для сравнения в Realtime профили `--ambient`, `--ao` и `--ao-half`
дают полу одинаковую подсветку 0,35. Первый показывает исходное освещение,
два других добавляют экранное затенение в полном и половинном разрешении.
[Палитру терминала](HybridSdfEngine/Render/README.md) можно сочетать с любым
профилем консоли. По умолчанию сохраняется точный RGB.

`--lxui-live` запускает интерактивную сцену с разрешением рендера 320×180 по
умолчанию. Как и в консоли, SharpHook получает ввод глобально, даже без фокуса окна.
Режим `--lxui` открывает окно с одним кадром сцены без глобального перехвата ввода.
По умолчанию размер кадра 960×540. Можно передать ширину и высоту в пикселях.
При изменении размера окна картинка масштабируется с сохранением пропорций.
Режим `--textures` открывает в LXUI галерею из 12 [процедурных текстур](HybridSdfEngine/Textures/README.md).
В `--materials` можно сравнить 24 [готовых материала](HybridSdfEngine/Materials/README.md)
на одинаково освещённых шарах. Для крупного плана укажите имя, например `--materials Copper`.
Режим `--gold` показывает тот же шар с [сусальным золотом](HybridSdfEngine/Materials/MetalFoilMaterial.cs),
что и в демосцене, крупным планом в LXUI. Кадр 800×800 использует Realtime и SSAA 4×.
Эти режимы просмотра работают без игрового цикла и глобального перехвата ввода.

Режим [`--relay`](AstralGates/RelayDemo.cs) запускает анимацию в LXUI без глобального
перехвата ввода. Один [SdfRelayObject](HybridSdfEngine/SDF/Objects/README.md#фигура-по-функции)
задаёт медную фигуру, в которой два шара плавно сливаются с кольцом.
Режим `--relay --steps` показывает [карту шагов SDF](HybridSdfEngine/Render/Pipeline/README.md#карта-шагов-sdf).

`Checks` работает без глобального ввода и FFmpeg. Он сравнивает обычный и
ускоренный поиск пересечений и теней, проверяет выбор света, карты отражений,
смену сцены, кадры обоих рендереров и накопление. При ошибке процесс завершится
с ненулевым кодом. В дополнительных локальных материалах встречаются команды
для каталога `Tests/`. Этот каталог в Git не входит.

`--bench` сравнивает линейный обход с BVH на одних и тех же лучах 160×90.
Микротест выполняет девять пар однопоточных замеров после прогрева и включает
обновление границ. Отдельный тест рендерит сцену из 64 сфер в Realtime,
проверяет точное совпадение RGB и выводит медиану 15 серий по шесть кадров.
Затем `--bench` замеряет весь кадр демосцены с кодированием ANSI и записью в пустой поток.
`--compare` сравнивает пять профилей при 60 Гц без окна и записывает
[таблицу и журнал кадров](Checks/README.md#сравнение-профилей-и-сцен).
Для сравнения терминала и окна служат `--terminal` и `--lxui`, для сверки пикселей между версиями
служит `--frames`. [Сценарии, метрики и результаты](Checks/README.md) описаны отдельно.
В приложении F9 показывает P95, превышения бюджета, пропуски и время этапов кадра.
F2 открывает [меню отладки](AstralGates/Input/README.md) с вкладками Render,
Scale и Playback. В терминале вкладка Output позволяет сравнить палитры на паузе.
F10 скрывает и возвращает отладочную панель.

## Как запустить другую игру

Добавьте ссылку на `HybridSdfEngine.csproj` и унаследуйте класс игры от
[Game](HybridSdfEngine/Core/Game.cs). В конструктор передайте конвейер с собственной
сценой и камерой. Реализуйте `Update(GameTime)` и верните флаги изменений сцены.
Через аргумент `frames` можно передать свой `IFramePipeline` или выбрать
[профиль проходов](HybridSdfEngine/Render/Pipeline/README.md) для `FrameRenderer`.
В [примере](EngineChecks/ProbeGame.cs) игра сама завершает работу через `Exit()`.

```csharp
var game = new MyGame();
var output = new RgbaOutput(320, 180);
await game.RunAsync(output, cancellationToken: token);
```

`RunAsync` запускает одну сессию. После `Initialize` движок запускает переданный
`IInputSource`, если он есть. При выходе, отмене или ошибке вызывается `Shutdown`.
Владелец ввода и вывода освобождает их после завершения сессии. Для терминала
это делает [TerminalHost](HybridSdfEngine.Terminal/TerminalHost.cs).

## Жизненный цикл кадра

1. [EngineLoop](HybridSdfEngine/Core/EngineLoop.cs) читает ввод. В AstralGates
   `HandleInput` передаёт его меню или контроллеру камеры. Пауза и порядок
   переключения параметров принадлежат игре.
2. Симуляция получает фиксированный шаг `1 / updateRate` секунды. За одну итерацию
   учитывается до 0,1 с реального времени. На паузе долг не накапливается.
3. [FrameQueue](HybridSdfEngine/Render/Performance/FrameQueue.cs) объединяет изменения
   до следующего кадра. Целевой темп `targetFps` задаётся отдельно. По умолчанию оба
   значения равны 60. На паузе ограничитель пропускает обновления панели и накопление.
4. [FrameRenderer](HybridSdfEngine/Render/Pipeline/FrameRenderer.cs) сравнивает сцену,
   камеру и параметры с предыдущим кадром. При необходимости подготавливает индексы,
   сбрасывает историю, рассчитывает изображение и завершает все запросы к сцене.
5. Если `UpdateOverlay` сообщил об изменении панели, движок может переиспользовать кадр.
   `Draw` получает [Canvas](HybridSdfEngine/Graphics/Canvas.cs) в разрешении устройства.
   Холст масштабирует сцену ближайшим соседом. При совпадении размеров копия требуется
   только для редактирования пикселей. Интерфейс не меняет историю рендера.
6. [IFrameOutput](HybridSdfEngine/Render/IFrameOutput.cs) получает готовое изображение.
   Память действительна до завершения `PresentAsync`. Пока терминал асинхронно
   передаёт кадр, игра может обрабатывать ввод и выполнять следующие шаги симуляции.
   Движок ждёт освобождения буфера перед следующей трассировкой. В режиме `--buffered`
   адаптер копирует пиксели и освобождает исходный буфер до окончания записи.
   Изменять геометрию во время самой трассировки нельзя.

При включённом Auto [FrameBudget](HybridSdfEngine/Render/Performance/FrameBudget.cs)
учитывает стоимость кадра вместе с выводом. При перегрузке CPU он регулирует
качество самых затратных проходов и затем разрешение. При медленном выводе увеличивает
интервал отправки. [FrameStatistics](HybridSdfEngine/Diagnostics/FrameStatistics.cs)
считает P95 и превышения по последним 120 рассчитанным кадрам.

## Кадр без игрового цикла

`FrameRenderer.RenderToAsync` обслуживает терминал, оба режима LXUI и GIF.
Для одиночного кадра LXUI игра выбирает BSDF с одной выборкой и `RgbaOutput`. Для GIF задаёт шаг
анимации и BSDF с SSAA ×4, передаёт кадры в `GifWriter` по очереди. Оба пути
работают без панели и глобального ввода.

[RenderPipeline](HybridSdfEngine/Render/Pipeline/RenderPipeline.cs) и `RenderMode`
перешли в `HybridSdfEngine.Render`. Для игрового содержимого используйте
`demo.CreatePipeline()`, `demo.Update(dt)` и `demo.BakeEnvironment(pipeline.RealtimeRenderer)`.
Свойства `Time` и `Angle` находятся у `DemoScene`. Для собственной сцены достаточно
следующего низкоуровневого вызова.

```csharp
var pipeline = new RenderPipeline(scene, camera);
var shader = new Shader(320, 180, pipeline.RenderPixel, pipeline.RenderSample);

// Объекты и камеру можно изменить перед этим блоком.
using (pipeline.PrepareFrame())
{
    var pixels = shader.RenderWithGamma();
    // Цветовой буфер принадлежит Shader и используется повторно.
}
```

Оба режима используют один `SceneTracer`. Вызовите `PrepareFrame` ровно
один раз перед параллельной работой. Завершите все запросы до выхода из
блока. Внутри кадра геометрия, освещение, материалы, камера и параметры
рендерера должны оставаться неизменными. Вне блока `Trace`, `Occluded`
и одиночные лучи читают текущие объекты линейным перебором.

## Изменения сцены и индексы

`Scene` копирует списки и сохраняет ссылки на изменяемые объекты. По умолчанию
`PrepareFrame()` обновляет все данные. Если приложение отслеживает изменения,
можно объединять флаги `SceneChanges` через `|`. Первый кадр всегда готовится полностью.

| Изменение | Действие |
|---|---|
| `None` | Повторное использование индексов, например при движении камеры |
| `Transform` | Обновление границ движущихся объектов |
| `Geometry` | Пересчёт границ всей геометрии, включая статическую |
| `Material` | Повторная проверка наличия прозрачных для теней материалов |
| `Lighting` | Обновление позиций и максимальной мощности в дереве света |
| Новый состав | Вызов `pipeline.ReplaceScene(builder.Build())` между кадрами |

У всех [встроенных примитивов](HybridSdfEngine/SDF/Objects/README.md) есть локальная
точка вращения `Pivot`. При вызове `Rotate` она сохраняет мировое положение
`WorldPivot`, а локальное начало объекта `Position` может перемещаться.
Задание `Pivot` само по себе не меняет геометрию кадра.

`Membership` обновляет производные данные действующего снимка. Сам состав задаёт
новый `Scene`. При замене сохраняются настройки рендереров и камера, очищаются
общие пространственные пробы и карты отдельных объектов. Базовое окружение
`EnvironmentLight` остаётся у рендерера. Запечённые карты при необходимости
обновляйте явно после изменения света, материалов или статической геометрии.

По умолчанию двигаться могут все объекты. Для сцены с большим статическим
фоном передайте движущееся подмножество в `builder.Build(dynamicObjects)`
или `new Scene(objects, lights, dynamicObjects)`. Тогда при `Transform`
обновляется только динамическая ветвь. Если сместился статический объект,
укажите `Geometry` или вызовите `PrepareFrame()` без параметров.

Для аналитических примитивов и пошаговой трассировки строятся отдельные BVH
с делением по медиане длинной оси. Группы меньше восьми объектов обходятся
напрямую. Бесконечные плоскости и пользовательские объекты без
`IBoundedObject` проверяются отдельно. На равном расстоянии выигрывает
первый объект исходной группы. Для пользовательской SDF расстояние от точки
до её AABB должно быть нижней границей модуля `DistanceTo`. Не указывайте
границы, если функция не даёт такой гарантии. `Map` и `GetClosestObject`
продолжают работать со знаковыми расстояниями полным перебором.

Узлы хранятся в массивах. Пересечение луча с AABB использует векторные
операции `Vector3` и отдельную обработку параллельных осей. Обновление границ
сохраняет структуру дерева. При значительной перестановке объектов можно
перестроить его через `ReplaceScene`. Для сравнения с линейным обходом задайте
`pipeline.Renderer.Tracer.UseAcceleration = false` перед началом кадра.

## Изображение и ввод

`Shader` распределяет блоки пикселей между рабочими потоками. Цвет, накопление
и пространственная фильтрация рассчитываются в линейном пространстве.
Гамма применяется перед выводом. При смене разрешения используется запасной
выходной буфер последнего размера. Буферы фильтра и истории создаются по запросу.

- [Управление, масштаб и статистика](AstralGates/Input/README.md)
- [Вывод и накопление](HybridSdfEngine/Render/README.md)
- [Освещение и пробы](HybridSdfEngine/Render/Environment/README.md)
- [Геометрия и трассировка](HybridSdfEngine/SDF/README.md)
- [Системный ввод и ограничения SharpHook](HybridSdfEngine/Input/README.md)
- [Экспорт GIF](HybridSdfEngine/Export/README.md)
