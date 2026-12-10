# Вклад участников

Проект выполняется одним участником (согласовано с преподавателем).

## M1

| Результат | Вклад | Проверяемый след |
| --- | --- | --- |
| Паспорт продукта | Адаптировал тему 23 под посылки магазина одежды: три роли с разными правами, жизненный цикл посылки, три сценария, автоматический возврат по истечении срока хранения | [`PROJECT.md`](PROJECT.md), commit [0a22aaa](https://github.com/fkfkya/SO/commit/0a22aaa) |
| SR-01…SR-11 | Сформулировал требования и критерии приёмки, отделил предметные правила без SR; по модели угроз добавил SR-10, SR-11 и дополнил SR-03 одновременными переходами | [`S02/SECURITY_REQUIREMENTS.md`](S02/SECURITY_REQUIREMENTS.md), commits [21aee06](https://github.com/fkfkya/SO/commit/21aee06), [77b61c3](https://github.com/fkfkya/SO/commit/77b61c3), [6703627](https://github.com/fkfkya/SO/commit/6703627) |
| Модель угроз T-01…T-10 | Построил архитектурный вид, выделил границу TB-2 (сервис не видит пункт выдачи), обосновал приоритетный набор T-01, T-02, T-04, T-07 | [`S03/THREAT_MODEL.md`](S03/THREAT_MODEL.md), commit [6703627](https://github.com/fkfkya/SO/commit/6703627) |
| D-01…D-04 | Решения по всему приоритетному набору; контрпример к SR-03 (одновременные выдача и автоматический возврат) и уточнение цепочки в D-03; сравнение двух способов подтверждения выдачи в D-04 | [`S04/DESIGN_DECISIONS.md`](S04/DESIGN_DECISIONS.md), commit [f2353d6](https://github.com/fkfkya/SO/commit/f2353d6) |
| Запускаемая основа | Веб-API на ASP.NET Core + PostgreSQL: вход с JWT, чтение посылок через `ParcelAccess.VisibleTo` (D-01), модели ответа по ролям и запрет лишних полей (D-02), тестовые данные, тесты на PostgreSQL в Docker; инструкция запуска | [`EK1/README.md`](EK1/README.md), [`EK1/tests`](EK1/tests/DressTrack.Api.Tests), commits [6d4d3fb](https://github.com/fkfkya/SO/commit/6d4d3fb), [2b78f18](https://github.com/fkfkya/SO/commit/2b78f18), [377542d](https://github.com/fkfkya/SO/commit/377542d) |
