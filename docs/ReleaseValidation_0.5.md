# Festivizer 0.5.0-rc2 · 21.12.2026

**Пользователь принял Festivizer 0.5.0 RC2** сообщением «версия принята мной». Отдельные результаты [V-H1/V-H2](TestingOnOtherPCs_0.5.md) не предоставлены. Манифест отражает состояние до приёмки. Версия 0.5.0-rc1 сохранена отдельно. Поведение приложения и схема JSON прежние. Заменена иконка EXE, окна и трея по предоставленному изображению. Исходный Festivizer.png сохранён, Build-Icon.ps1 исключает чёрные поля и корректирует гамму миниатюры 16 px. Все шесть кадров ICO проверены в опубликованных EXE и DLL побайтово.

Сборки Debug и Release успешны. Для каждой конфигурации проверены 331 логический тест и пять последовательных оконных прогонов по 54 PASS. В summary.json сверены хеши, результаты и cleanup, в supervisor.json подтверждены завершение и отсутствие таймаутов. Коды выхода 0, автоматических FAIL, SKIP, BLOCKED и NOT_RUN нет.

| Конфигурация | PASS | run-id |
|---|---:|---|
| Debug | 331 | logic-20261221-180828-668-15b8eb7400e24b56a4328b9116265d6b |
| Debug | 54 | desktop-20261221-180829-139-cbbcd3458abe45de8c70a476edbe8495 |
| Debug | 54 | desktop-20261221-180832-160-2b06876a865649d3a9026f2b92f56a52 |
| Debug | 54 | desktop-20261221-180834-835-84dbac1df4c44206bd39137027d8d300 |
| Debug | 54 | desktop-20261221-180837-533-11152588323f48299ee8b877ffa3ce4c |
| Debug | 54 | desktop-20261221-180840-159-af01d44a531041cca7fad8849fedd3f9 |
| Release | 331 | logic-20261221-180844-049-cfb58c6687ff40c58ca9925106cdd17d |
| Release | 54 | desktop-20261221-180844-413-6d456969800844a3897d0d3abd55dc61 |
| Release | 54 | desktop-20261221-180847-181-addbe35602d8478db9835c976fcdb6cf |
| Release | 54 | desktop-20261221-180849-858-02ee2545ae1242479ad8fdd2eaa5aed9 |
| Release | 54 | desktop-20261221-180852-537-dd99e2f2e18044d5a16df46238bde52b |
| Release | 54 | desktop-20261221-180855-171-abe8462a2cc649838cc93858c7fffc13 |

Публикация win-x64 self-contained в artifacts/publish/win-x64-0.5.0-rc2. Архив Festivizer-0.5.0-rc2-win-x64.zip и manifest.json в artifacts/release/0.5.0-rc2/. Совпадают имена и SHA-256 всех 473 файлов.

| Объект | SHA-256 |
|---|---|
| EXE | 0A2B28839193A84F25A045015344A67D8D7FE4E13129A94B0D6F0AA4DF11A277 |
| DLL | 95F2D16F3D290A76CB6425FD738DCCC083E292944E4129F85BC95E4ABE74F183 |
| ZIP | E5F918F62DC534F98D14AFD532CE2F098F0A8FED8B301D9842BC129599CF48ED |

---

# Festivizer 0.5.0-rc1 · 21.12.2026

**Готова к ручной проверке.** [V-H1/V-H2](TestingOnOtherPCs_0.5.md) — NOT_RUN, оставлены пользователю. [Покрытие](TestCoverage_0.5.md) · [Передача](Handoff_0.5.md) · [Порядок проверок](../doc/Festivizer_Release_Checks.md).

База — [принятая 0.4.0 RC1](ReleaseValidation_0.4.md), feature/0.4-part1 поверх f7427e855a72eae2075825b516622ec5066501da. Совпали 52/52 исходных хеша, EXE, DLL и архив. Дополнительные материалы касались документации и ТЗ. До изменений повторены Debug и логика 310 PASS (logic-20261221-174935-114-2d674a0a21b34cd4bf1fb2106e177e13). Исходная серия 0.4 в отчёте базы — по 310 PASS и 5 × 52 в обеих конфигурациях. Первой попытке сборки в песочнице был недоступен NuGet.Config. Повтор с доступом SDK прошёл.

## Итоговая серия

Windows 11 x64 build 26200, SDK 10.0.400, .NET 10.0.11. Сборки Debug и Release прошли без ошибок и предупреждений. Проверены summary.json и исходные хеши, для оконных запусков также supervisor.json, cleanup PASS, stopConfirmed, timeout false и childExitCode 0. Все коды выхода 0. Обязательных автоматических FAIL, SKIP, BLOCKED и NOT_RUN нет. Папки прогонов — `artifacts/validation/0.5.0/<run-id>/`. Два предварительных успешных запуска сохранены отдельно от подсчёта итоговой серии. При разработке исправлена ошибка компиляции обращения к SystemInformation.

| Конфигурация | PASS | run-id |
|---|---:|---|
| Debug | 331 | logic-20261221-175521-195-3974cad112a64a908b44ac56c9f33808 |
| Debug | 54 | desktop-20261221-175521-538-e7fa35cbf01549b9840da06b82336613 |
| Debug | 54 | desktop-20261221-175524-500-55145d5dd1fe4ce198dac9366dd83df1 |
| Debug | 54 | desktop-20261221-175527-110-66c4cf4185d348f1a72c7a3811dad2f2 |
| Debug | 54 | desktop-20261221-175529-623-2d8573f0161b456aaabb3fa04062d49d |
| Debug | 54 | desktop-20261221-175532-163-ccf15dc2cd2e498fae0bdd60abfa2637 |
| Release | 331 | logic-20261221-175536-070-eb85e3ffc86f47e5be92abd8c59c0208 |
| Release | 54 | desktop-20261221-175536-460-87a238bae73e49d6bacd9f044966de99 |
| Release | 54 | desktop-20261221-175538-986-53237e0481314807ab6cf448fae98bc5 |
| Release | 54 | desktop-20261221-175541-640-f28755c0fb7d44ee8ab5b85a68a0cb89 |
| Release | 54 | desktop-20261221-175544-241-106150cfd9d6435892cfe5a0d6bfbc8c |
| Release | 54 | desktop-20261221-175546-805-1746c2efcfdd4238b3c754f9bfc4cc8e |

## Автономный кандидат

Публикация Release win-x64 self-contained, Microsoft.NETCore.App и Microsoft.WindowsDesktop.App 10.0.11. В `artifacts/publish/win-x64-0.5.0-rc1/` проверены свойства GarlandForWindows.exe и GarlandForWindows.dll — Festivizer, ProductVersion 0.5.0-rc1, FileVersion 0.5.0.0. В `artifacts/release/0.5.0-rc1/` находятся Festivizer-0.5.0-rc1-win-x64.zip и manifest.json с 58 хешами исходных файлов. Проверены уникальность имён, число и SHA-256 всех 473 файлов ZIP относительно публикации.

| Объект | SHA-256 |
|---|---|
| EXE | F3C8ED8395DB4A858DC7A1A5D2C5DCC94B2F70034DA8881AC034FFB50F5267B2 |
| DLL | 286B00617B7CFEA291A33A225EC58B6A5FFDE049FE6CE6EEBB5D656263C2A07C |
| ZIP | 6D1B5AAF3DFE53050EE1D8E58C4045927A2AEF2E4D93B12F5C3189D28A57D9BF |

Оконные тесты используют отдельный исполняемый стенд. Ручной запуск архива, физические дисплеи, Snap, P01 и чистая Windows без .NET не проверялись. Кандидат не опубликован. При изменении бинарников использовать новый номер RC и повторить серию.
