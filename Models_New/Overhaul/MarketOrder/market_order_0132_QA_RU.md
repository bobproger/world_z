# 0.13.2: закупка материалов — самостоятельный патч
Файл market_order_0132.patch. База e5aff74. Накладывается от корня репозитория (git apply --check). Исходные e5aff74 GameSession.cs, Treasury.cs, BuildingScreen.cs и OnlineTests.cs сверены по Git blob SHA. Кирпичные/деревянные стены, цикл дня, волны и сохранения не менялись.

Сервис «Докупить» остался мгновенным, с той же фиксированной наценкой 1.5× базовой цены, доступен хозяину рядом с постройкой при рынке. Теперь он проверяет допустимость следующего уровня, полный реальный ассортимент соседей (при нехватке может собрать один заказ из двух городов), золото и совместную ёмкость сумки/общих складов. Частичный заказ не проводится. Покупателю нельзя заплатить за заказ при невозможности улучшения. При успехе соседний запас уменьшается, продавцы получают ровно сумму заказа; цена округляется один раз. При отсутствии товара старый экран показывает неактивное «Нет у соседей: ...». Быстрая проба не расходует конечные запасы. Никаких новых полей сохранения или сетевого протокола.

## QA
- ChangedStockBetweenQuoteAndClickIsNotACharge — PASS
- NoMoneyOrNoRoomIsAtomic — PASS
- RangeAndHeartCapStillApply — PASS
- ShortStockAndClosedResearchNeverCharge — PASS
- SplitDeliveryPaysOnceAndPersistsWithoutNewSaveFields — PASS
- TrialDoesNotConsumeRealKingdomStock — PASS
- прежний GuestTradesOnceAndTheTreasuryIsShared — PASS
- HostsMarketOrderConsumesBothRealStocksAndMirrors — PASS
- прежний MissingMaterialsAreBoughtForGoldWhenThereIsAMarket — PASS

Всего 9/9, NUnit 3.14 / .NET 8, реальное C# ядро и симулированные HostSide/GuestSide; время тестов 7.7470 с. Проверка git apply --check на точных исходных файлах PASS. Отдельный Regression test для гостя: покупку может инициировать только хозяин, общий кошелёк 200→56, два реальных запаса кристаллов 4 и 2→0, купленное 6 в общем складе видно обоим.

Сохранение/загрузка уже используют Realm.Stock/Coins и Inventory; новых схем нет. Примечание: диагностические тесты старого поведения лежат отдельно и не входят в патч. Нативный Unity Player и Android здесь не запускались. При интеграции проверить тесный экран карточки 16:9 и 20:9, список покупок при закрытом исследовании, отсутствие товаров и успешную поставку, а также повторный вход гостя.

Финальный SHA-256 патча: 62b275f1c0c4ea2996c45acfd34d7190958673ba82c4a542a1ddab521a59eae8.
