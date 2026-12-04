# Agent 03 — Known Limitations

- Текущий интегрированный срез покрывает каталог, закупки и базовый WMS; полноценные sales, CRM, delivery, fleet и marketing endpoints отсутствуют.
- UI для новых distribution modules отсутствует.
- FEFO/FIFO, reservation concurrency, negative available stock и branch isolation ещё не подтверждены PostgreSQL/API тестами.
- Связь закупки с кредиторской задолженностью Agent 02 требует интеграционного сценария.
- GPS и ROI не представлены как фактические данные без провайдера и достаточной исходной статистики.
