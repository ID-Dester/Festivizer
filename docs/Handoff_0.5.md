# Передача Festivizer 0.5.0-rc2 → 0.9

Работать во вложенном Festivizer-0.3 с GarlandForWindows.sln. Ветка feature/0.4-part1, HEAD f7427e855a72eae2075825b516622ec5066501da. База 0.4.0 RC1 принята пользователем. На входе совпали 52 хеша исходников, EXE, DLL и ZIP. Принятая база для 0.9 — тег v0.5.0-rc2. Манифест сформирован до коммита, при сверке учитывать нормализацию окончаний строк Git.

RC2 заменяет значок EXE, настроек и трея на пиксельный степлер с гирляндой. Папки RC1 сохранены. Кандидат находится в `artifacts/publish/win-x64-0.5.0-rc2/`. Архив и manifest.json в `artifacts/release/0.5.0-rc2/`. Сверить хеши перед изменениями. [Серия](ReleaseValidation_0.5.md) прошла в Debug и Release, по 331 логической проверке и пять раз по 54 оконных. Пользователь принял 0.5.0 RC2. Отдельных результатов [V-H1/V-H2](TestingOnOtherPCs_0.5.md) нет.

## Схема 4

К прежним полям добавлены animationMode (static, twinkle по умолчанию, wave, colorCycle), bulbDensityPercent (50–150, шаг 5, исходно 100), wireThicknessDip (0,5–3, шаг 0,5, исходно 1,5). В JSON дробная точка. Схемы 1–3 мигрируют в памяти, первая получает primary. Версии выше 4 защищены до явного сброса и применения. До сохранения через форму или трей нужна копия схемы 3 для отката. Каталог AppData, EXE, mutex и Run прежние.

## Воспроизведение и измерения

- AnimationPhase.Update получает монотонные секунды, скорость в процентах и признак работы. Для фазы 1,5 с вызвать Update(0, 100, true), затем Update(1.5, 100, true). Для растра задать GarlandVisual.Phase, вызвать InvalidateVisual и отрисовать как в RenderScenarios. Волна на 0/1,5/3/4,5 с проходит четверти контура, цикл цветов повторяется через 12 с. Зафиксировать размер, DPI, FrameDrawing и настройки. Пользовательского переключателя фиксации времени нет.
- ApplicationHost.UpdateAnimation и AnimationTimer.Update обслуживают живые поверхности и отдельную фазу черновика одним таймером. Считать тики, вызовы GarlandVisual.Rebuild и DrawGarland, аллокации при переносе и смене плотности. FrameMotion не менялся.
- Для [0.9](../doc/GarlandForWindows_0.9_SPEC.md) сначала воспроизвести базу по [общему порядку](../doc/Festivizer_Release_Checks.md). На своих HWND измерять команду движения, LOCATIONCHANGE, очередь RefreshScheduler, FollowWindow, расчёт FrameLayout, Place и подтверждение границ. Сравнить p50/p95/max, ошибку в px и стабилизацию. Проверить Measure-ProcessResources.ps1 для Twinkle, Wave 150%, Static и скрытого состояния. Фиксировать CPU, working set, private bytes, GC, HWND, USER/GDI. Длинный P01 и чистая Windows остаются на 1.0.
