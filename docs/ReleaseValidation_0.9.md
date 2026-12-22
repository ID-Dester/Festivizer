# Festivizer 0.9.0-rc1 · 21.12.2026

**Пользователь принял Festivizer 0.9.0 RC1 23.12.2026.** Отдельные результаты [S-H1–S-H4](TestingOnOtherPCs_0.9.md) не предоставлены. Манифест отражает состояние при упаковке, до приёмки и коммита. [Покрытие](TestCoverage_0.9.md) · [Сравнение](Performance_0.9.md) · [Передача](Handoff_0.9.md).

Вложенный Festivizer-0.3, feature/0.4-part1, исходно чистый HEAD ebe93680c44372c92c3cc948f8c659a193cae3c0, тег v0.5.0-rc2. До изменений совпали 59 исходных хешей и SHA-256 EXE, DLL и архива с манифестом принятой 0.5. В песочнице SDK не прочитал NuGet.Config. Повтор с доступом к конфигурации успешен.

Windows 11 x64 26200, SDK 10.0.400, .NET 10.0.11. Сборки Debug и Release без ошибок и предупреждений. Проверены summary.json, хеши исходников и тестовых сборок кандидата, supervisor.json, cleanup PASS, exit 0, stopConfirmed и отсутствие таймаутов. Ни одного FAIL, SKIP, BLOCKED или NOT_RUN в обязательной серии. Предварительные отладочные запуски не включены. Локальные данные находятся в `artifacts/validation/<версия>/<run-id>/`.

## Отдельные пробы

Снимок snapshot-20261221-230200642 показал два монитора и две панели, занятых экранов 0. panel-smoke-20261221-230200998 подтвердил размещение и освобождение. region-smoke-20261221-230201516 подтвердил регион 100 × 100. Целевое поле каждой пробы PASS. Код 2 штатный для отдельных проб без выполнения остальных тестов.

Самопроверки Release с бюджетом 3 с. В hangwindow обнаружены пять HWND дочернего процесса, включая HWND 13895800 из progress.json. После принудительной остановки сохранилось 0. Для обоих зависаний остановка подтверждена, исполнение finally неизвестно. Для остальных отказов проверено отклонение отсутствующего, противоречивого или неполного отчёта. Таймаут в обычных запусках не менялся.

~~~text
pass desktop-20261221-230153-136-85af15c06cfb48ffbd4e9228c58fc2b6 exit=0 timeout=False before=0 after=0
hang desktop-20261221-230153-399-dabf465942e9494ea5f84a1f74634478 exit=1 timeout=True before=0 after=0
hangwindow desktop-20261221-230156-436-6047f458230248f5abffcf5e3a1da5da exit=1 timeout=True before=5 after=0
crash desktop-20261221-230159-483-4f045edf96e34786a3c535121bb2896a exit=1 timeout=False before=0 after=0
mismatch desktop-20261221-230159-591-ee84da648410475a98c9e9c21edfa18d exit=1 timeout=False before=0 after=0
partial desktop-20261221-230159-854-61c8409b44fe4a44835a22cde63e83ec exit=1 timeout=False before=0 after=0
contradiction desktop-20261221-230200-128-61a1b619177a438f8e07ed740be8c639 exit=1 timeout=False before=0 after=0
invalidstatus desktop-20261221-230200-387-9684e48c2b5a4586bccceb1ca5b45a36 exit=1 timeout=False before=0 after=0
~~~

Самопроверка измерителя в tests/Bench/CheckSampler.ps1 обнаружила, что без явного exit 0 успешный повтор мог сохранить прежний LASTEXITCODE. После исправления в artifacts/sampler-cd4797a5-7fbc-4a14-8381-9f03da76336f подтверждены отказ по версии 0.5.0 для тестового процесса 0.9.0 (performance-20261221-230410-760-a475f043685149008f19b1e71c598dc4, exit 1) и PASS с двумя отсчётами, сверкой идентичности и runtimeCounters NOT_RUN без утилиты (performance-20261221-230410-915-aa6e0f5e72794490848b229dd1af48a9, exit 0). Эта правка PowerShell не меняет расчёт метрик и бинарники.

## Штатная серия

| Версия | Сборка | PASS | Run-id |
|---|---|---:|---|
| 0.5.0 | Debug | 54 | [desktop-20261221-224356-756-969fa2f45c9b486e8d6c7b676eacfd16](../artifacts/validation/0.5.0/desktop-20261221-224356-756-969fa2f45c9b486e8d6c7b676eacfd16/summary.json) |
| 0.5.0 | Debug | 54 | [desktop-20261221-224400-430-ad87a01b58274f41829d9de68cb75d41](../artifacts/validation/0.5.0/desktop-20261221-224400-430-ad87a01b58274f41829d9de68cb75d41/summary.json) |
| 0.5.0 | Debug | 54 | [desktop-20261221-224403-383-950c627dec264575ba92ec8b1bcd65c1](../artifacts/validation/0.5.0/desktop-20261221-224403-383-950c627dec264575ba92ec8b1bcd65c1/summary.json) |
| 0.5.0 | Debug | 54 | [desktop-20261221-224406-251-edfae00f50d34a23bad3e03f1362dd27](../artifacts/validation/0.5.0/desktop-20261221-224406-251-edfae00f50d34a23bad3e03f1362dd27/summary.json) |
| 0.5.0 | Debug | 54 | [desktop-20261221-224409-099-233e786fb70e41788bb4a5ac6bc8ab3d](../artifacts/validation/0.5.0/desktop-20261221-224409-099-233e786fb70e41788bb4a5ac6bc8ab3d/summary.json) |
| 0.5.0 | Debug | 331 | [logic-20261221-224356-229-73da0106554c4a8d9e08bab4bdb471cf](../artifacts/validation/0.5.0/logic-20261221-224356-229-73da0106554c4a8d9e08bab4bdb471cf/summary.json) |
| 0.5.0 | Release | 54 | [desktop-20261221-224413-878-3cb0fd95695047e3a296a4960119c9d9](../artifacts/validation/0.5.0/desktop-20261221-224413-878-3cb0fd95695047e3a296a4960119c9d9/summary.json) |
| 0.5.0 | Release | 54 | [desktop-20261221-224416-890-c53a83fafac44ddbbaf14267ab87e18c](../artifacts/validation/0.5.0/desktop-20261221-224416-890-c53a83fafac44ddbbaf14267ab87e18c/summary.json) |
| 0.5.0 | Release | 54 | [desktop-20261221-224419-787-855c906f058f4f33b2aa206e9eb33359](../artifacts/validation/0.5.0/desktop-20261221-224419-787-855c906f058f4f33b2aa206e9eb33359/summary.json) |
| 0.5.0 | Release | 54 | [desktop-20261221-224422-630-72f4f8a9eee24b31b7783a1b001ff501](../artifacts/validation/0.5.0/desktop-20261221-224422-630-72f4f8a9eee24b31b7783a1b001ff501/summary.json) |
| 0.5.0 | Release | 54 | [desktop-20261221-224425-503-d3c5979de07547a2a59ef01bcf513498](../artifacts/validation/0.5.0/desktop-20261221-224425-503-d3c5979de07547a2a59ef01bcf513498/summary.json) |
| 0.5.0 | Release | 331 | [logic-20261221-224413-460-b0b67abf11454832b1db89f3a96bcc05](../artifacts/validation/0.5.0/logic-20261221-224413-460-b0b67abf11454832b1db89f3a96bcc05/summary.json) |
| 0.9.0 | Debug | 55 | [desktop-20261221-230015-704-03253cc7144f44dcb555278c10fe344d](../artifacts/validation/0.9.0/desktop-20261221-230015-704-03253cc7144f44dcb555278c10fe344d/summary.json) |
| 0.9.0 | Debug | 55 | [desktop-20261221-230025-483-1e5b27a97bba417b96e3f2195f973961](../artifacts/validation/0.9.0/desktop-20261221-230025-483-1e5b27a97bba417b96e3f2195f973961/summary.json) |
| 0.9.0 | Debug | 55 | [desktop-20261221-230034-887-1d5c724df65a4f05a862ed019f9efe9a](../artifacts/validation/0.9.0/desktop-20261221-230034-887-1d5c724df65a4f05a862ed019f9efe9a/summary.json) |
| 0.9.0 | Debug | 55 | [desktop-20261221-230044-429-4c6eb886b4e24620b551af2e6798fe68](../artifacts/validation/0.9.0/desktop-20261221-230044-429-4c6eb886b4e24620b551af2e6798fe68/summary.json) |
| 0.9.0 | Debug | 55 | [desktop-20261221-230054-039-e3b6e3e64b79451bbf4caefc6f7f1eda](../artifacts/validation/0.9.0/desktop-20261221-230054-039-e3b6e3e64b79451bbf4caefc6f7f1eda/summary.json) |
| 0.9.0 | Debug | 337 | [logic-20261221-230015-321-ba0c5c1435874e32ad7b50ac04080f55](../artifacts/validation/0.9.0/logic-20261221-230015-321-ba0c5c1435874e32ad7b50ac04080f55/summary.json) |
| 0.9.0 | Release | 55 | [desktop-20261221-230105-033-f49cefe34b6d4c368c0f8f8d13e56c88](../artifacts/validation/0.9.0/desktop-20261221-230105-033-f49cefe34b6d4c368c0f8f8d13e56c88/summary.json) |
| 0.9.0 | Release | 55 | [desktop-20261221-230114-492-08417fb55dfb4a509f3c570a11220117](../artifacts/validation/0.9.0/desktop-20261221-230114-492-08417fb55dfb4a509f3c570a11220117/summary.json) |
| 0.9.0 | Release | 55 | [desktop-20261221-230124-106-3f4a10a5205441adb0f1ad11929a955a](../artifacts/validation/0.9.0/desktop-20261221-230124-106-3f4a10a5205441adb0f1ad11929a955a/summary.json) |
| 0.9.0 | Release | 55 | [desktop-20261221-230133-820-e76e839c9061417f98263a742ee2770d](../artifacts/validation/0.9.0/desktop-20261221-230133-820-e76e839c9061417f98263a742ee2770d/summary.json) |
| 0.9.0 | Release | 55 | [desktop-20261221-230143-560-6851c2083b0d4dd788ccbd4c82e35d65](../artifacts/validation/0.9.0/desktop-20261221-230143-560-6851c2083b0d4dd788ccbd4c82e35d65/summary.json) |
| 0.9.0 | Release | 337 | [logic-20261221-230104-738-9fa7034ba7444c0090548239963777eb](../artifacts/validation/0.9.0/logic-20261221-230104-738-9fa7034ba7444c0090548239963777eb/summary.json) |

## Поставка

Автономная Release win-x64, Microsoft.NETCore.App и Microsoft.WindowsDesktop.App 10.0.11. Свойства EXE и DLL совпадают, Festivizer, ProductVersion 0.9.0-rc1, FileVersion 0.9.0.0. [Папка](../artifacts/publish/win-x64-0.9.0-rc1/) · [ZIP](https://github.com/ID-Dester/Festivizer/releases/download/v0.9.0-rc1/Festivizer-0.9.0-rc1-win-x64.zip) · [Манифест](https://github.com/ID-Dester/Festivizer/releases/download/v0.9.0-rc1/manifest.json). Уникальные имена и SHA-256 всех 473 файлов архива совпали с папкой поставки. Зафиксированы 64 хеша исходников и состояние рабочего дерева.

| Файл | SHA-256 |
|---|---|
| EXE | 9FB0267AC23A8A3C0E30D41822AE3D2B031F3D63A2B4BE010F8A5A992AB09453 |
| DLL | F2BDB7174E57C3BD94674E400A0FF086E324CC4ABBAE74D5D50CA43271C4FF0A |
| ZIP | 2F520B8829EE59098AA576949691B645C355304584917F5E38ABB3351B4AB482 |

Автотесты запускали отдельные стенды. Поставку не запускали вместо программы пользователя. Длительный P01 и проверка на чистой Windows отложены до 1.0.
