# Slot

<img src="branding/Slot.svg" alt="Значок Slot" width="56">

Настраиваемые виджеты для рабочего стола: часы, погода, календарь, заметки, фото и видео. Музыкальный виджет показывает обложку, текст песни и визуализацию звука. Свой виджет можно собрать в конструкторе.

[![Скачать Slot для Windows 10 и 11 (64 бита)](branding/download-slot.svg)](https://github.com/uvi0n/Slot/releases/latest/download/Slot.exe) [![Скачать Slot для macOS 13+ (Preview)](branding/download-slot-macos.svg)](https://github.com/uvi0n/Slot/releases/download/v1.3.35/Slot-macOS-0.1.0-preview.zip)

Скачайте и запустите **Slot.exe**. Если кнопка не сработала, откройте [последний релиз](https://github.com/uvi0n/Slot/releases/latest) и выберите **Slot.exe** в разделе **Assets**. Установщик не нужен. Требуется Windows 10 или 11 (64 бита).

**macOS 13+ (Preview):** один ZIP для Apple Silicon и Intel. Распакуйте архив: внутри `Slot.app`. Эта сборка не нотарифицирована Apple, поэтому Gatekeeper может заблокировать запуск. [Что есть в Mac-версии](https://github.com/uvi0n/Slot/tree/a7d3e23c7147795c03100750370c1e18490f86ef/macOS).

## Глобальное изменение дизайна · 1.3.49

В «Моих виджетах» можно встроить одну стеклянную панель в копию статичных обоев Windows. Настоящие значки будут поверх, без вырезов. Кнопка возврата восстанавливает исходный фон.

Погода по часам использует город из настроек. Для табло транспорта нужны идентификатор остановки Digitransit и переменная среды `SLOT_DIGITRANSIT_KEY`; для футбольных матчей — ID команды и `SLOT_FOOTBALL_DATA_TOKEN`. Без настройки источника Slot не отправляет запросов и не выдумывает показания.


[Релизы GitHub](https://github.com/uvi0n/Slot/releases) · [История изменений](CHANGELOG.md) · [Сборка](BUILDING.md)

Помощь с разработкой: **uvi0n (Dot)**.
