# Festivizer 0.4.0-part1 · Передача от 13.12.2026

Рабочий корень — вложенный репозиторий `Festivizer-0.3` с [ТЗ части 1](../doc/GarlandForWindows_0.4_Part1_SPEC.md). Ветка `feature/0.4-part1` создана из `feature/0.3-compatibility`, HEAD `f7427e8` соответствует 0.2.3. Фактическая база — незакоммиченная 0.3.0-rc2 с FrameMotion и MonitorSelection. До правок совпали все 47 sourceHashes из `artifacts/release/0.3.0-rc2/manifest.json`. Продолжать в этом рабочем дереве, включая новые файлы вне индекса. Коммитов и публикации не было. Часть 2 не начата.

## Что изменено

- Native и WindowTracker собирают WindowSnapshot с HWND, PID, Bounds, BoundsSource, Fullscreen, Eligible, Maximized, SquareCorners и CaptionButtons. Пригодность обычного окна отделена от развёрнутого состояния. Если остались только границы GetWindowRect, рамку скрываем из-за невидимых полей.
- ApplicationHost.Refresh и FrameMotion.Follow используют VisibilityPolicy.ApplyFrame. Сохранены проверки меню и контекста, исключения при полной сверке, срок снимка движения менее 100 мс, проверка HWND/PID и сохранение Z-order. Изменение Work запрашивает полную сверку. Таймеры, настройки, автозапуск и оформление панелей сохранены.
- Чистый расчёт и передача рисунка имеют следующие сигнатуры.

```csharp
FrameLayout FrameLayoutPolicy.Calculate(WindowSnapshot window,
    IReadOnlyList<MonitorSurface> screens, string? previous, IReadOnlySet<string> occupied)
void FrameOverlayController.Update(WindowSnapshot snapshot, FrameLayout layout, bool verifyOrder)
void IFrameSurface.Place(FrameLayout layout, bool preserveZOrder)
void WpfFrameSurface.Place(FrameLayout layout, bool preserveZOrder)
void GarlandOverlay.PlaceFrame(FrameLayout layout, bool preserveZOrder)
void GarlandVisual.SetDrawing(FrameDrawing value)
```

FrameLayout содержит Reason, MonitorKey, физические Bounds, Drawing и вычисляемый Mode. FrameDrawing хранит Mode, Dpi, локальные Clip и Buttons в физических пикселях, InsetDip и RadiusDip. WPF переводит отсечение в DIP по масштабу visual. Размер, тема, смена Drawing или событие DPI обновляют кэш. Чистое перемещение сохраняет геометрию.

## Правила и продолжение

- Hidden при недостоверной цели, fullscreen, отсутствии экрана, Work или DPI, развёрнутом окне и пересечении области рисунка с занятым экраном.
- Fitted, если наружные поля 12 DIP не помещаются в Work одного экрана. Выступ до 2 физических px за стык допустим. Overlay совпадает с видимым окном, провод смещён внутрь на 4 DIP, углы прямые. Отсечение по Work действует и на свечение, без новой стороны на границе.
- Restored для внутренних окон и настоящего пересечения экранов. MonitorSelection выбирает по площади, при равенстве предпочитает предыдущий экран. Один контур с полями 12 DIP. Радиус 8 DIP — эвристика с ограничением по длине сторон и учётом DONOTROUND. Область кнопок исключается по DWM, запасной прямоугольник справа сверху до 160 × 44 DIP.
- Точка подключения Maximized в следующем этапе — ветка `window.Maximized` в Calculate после проверки монитора. Согласовать FrameMode и защитные проверки в FrameOverlayController.Update и WpfFrameEnvironment.StillCurrent, обновить тесты запрета.

## Автоматические результаты

База Debug собрана, 241 PASS в `logic-20261213-015438-000-54846e4574b04e56b7bf630d49446a39` под 0.3.0. Итоговые прогоны из корня проекта по §4 ТЗ лежат в `artifacts/validation/0.4.0/<run-id>/`. Обе сборки без предупреждений и ошибок, все коды выхода 0. Хеши исходников сверены с итоговыми summary.json.

| Конфигурация | Стенд | PASS | run-id |
|---|---|---:|---|
| Debug | Logic | 277 | `logic-20261213-020031-535-9403f8f53f234100bbb8b9c197f97eb6` |
| Debug | Desktop | 40 | `desktop-20261213-020031-955-6f260b10bf0a43728a70b701283c0663` |
| Release | Logic | 277 | `logic-20261213-020034-568-02fc7ac7f353434ca811b92b4776693b` |
| Release | Desktop | 40 | `desktop-20261213-020034-906-073ee84db31e4502af7523dc794fdd4f` |

G-T1/G-T2 покрыты моделями зон, стыков, отрицательных координат, занятости и пяти DPI. G-T3 проверен RenderTargetBitmap, включая свечение, кнопки, малые углы, тему и фазу. G-T4 включает смену цели в ControllerScenarios и реальное тестовое окно с переходом Restored → Fitted → Restored, сверкой HWND, фокуса и границ, 24 шагами движения, меню и очисткой. Ранние ошибки ожидания координат и перерисовки в тестах исправлены. Известных открытых дефектов по итоговым прогонам нет.

## Осталось пользователю

- G-H1 не выполнен. В Проводнике и браузере проверить Win+Z, Win+стрелки, мышь, смену активной половины, разделитель, кнопки нестандартных заголовков и чистую соседнюю зону.
- G-H2 не выполнен. Повторить на втором экране с другим DPI, снять закрепление, перенести через стык, проверить отсутствие шва и остаточных ламп, прежний вид панелей.
