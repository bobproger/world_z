namespace Kotd.Tests
{
    /// <summary>Вопросы, на которые отвечают уже существующие проверки: у каждого названо имя той, что это доказывает.</summary>
    public partial class WhatIfTests
    {
        void Known()
        {
            Part("Начало, сердце, гибель");
            Ask("стоять весь день и ничего не делать", "Ночью мертвецы придут к сердцу и сломают его: поражение", "DoingNothingLosesTheHeart");
            Ask("вообще не поставить сердце", "Днём предупредят, а ночью мёртвые пойдут на самого героя. Кто стоит на месте, погибает, и партия кончается", "WithoutAHeartTheDeadComeForTheHeroOnTheVeryFirstNight");
            Ask("жить без сердца ночь за ночью", "Каждая охота сильнее прошлой, а в победы ночи не считаются", "EveryNightWithoutAHeartIsHarderAndCountsForNothing");
            Ask("убегать от охоты на другой край карты", "Не поможет: кто отстал, выйдет из леса уже рядом", "NobodyOutrunsTheHunt");
            Ask("ночевать без сердца в лесу", "Холод отнимет здоровье до 30, и раны не заживают", "ColdNightHurtsButAFireOrARoofSaves");
            Ask("сесть ночью у горящего костра", "Тепло. Но дрова кончаются: подбрасывай", "ColdNightHurtsButAFireOrARoofSaves");
            Ask("спрятаться ночью в доме", "Под крышей тепло, а дверь держит мертвецов недолго и потом падает", "ClosedDoorHoldsForAWhileThenFalls");
            Ask("прятаться в развалинах или при открытой двери", "Не спасёт: мертвецы войдут", "OpenDoorAndRuinsDoNotShelter");
            Ask("погибнуть, когда сердца нет", "Поражение: возвращаться не к чему", "HeroReturnsToLivingHeartButDiesForGoodWithoutIt");
            Ask("погибнуть, когда сердце стоит", "Вернёшься у сердца с половиной здоровья", "HeroReturnsToLivingHeartButDiesForGoodWithoutIt");
            Ask("погибнуть с полной сумкой", "Половина припасов останется там, где упал. Их можно подобрать", "FallenHeroLeavesHalfOfHisSuppliesAndReturnsSlowerEachTime");
            Ask("погибнуть несколько раз за одну ночь", "Каждый раз возвращаться дольше, до 24 секунд", "FallenHeroLeavesHalfOfHisSuppliesAndReturnsSlowerEachTime");
            Ask("погибнуть с мечом и доспехом", "Они останутся при герое: теряются только припасы", "FallenHeroLeavesHalfOfHisSuppliesAndReturnsSlowerEachTime");
            Ask("попасть под удар сразу после возвращения", "Две секунды герой неуязвим", "RevivedHeroIsSafeForAMoment");
            Ask("потерять сердце", "Поражение", "HeartDestroyedMeansDefeat");
            Ask("нажать «Продолжить» после поражения", "Игра вернёт к последнему вечеру", "DefeatReturnsToEveningAndDropsPendingSaves");
            Ask("поставить второе сердце", "Нельзя: «Сердце уже стоит»", "NeighboursAndHeartRules");
            Ask("строить без сердца", "Можно, но улучшать постройки нельзя", "StoneWallIsBuiltAtOnceWithoutTheHeart");
            Ask("поставить сердце вечером", "Этой ночью его ещё не найдут: нападут не раньше следующей", "EveryNightWithoutAHeartIsHarderAndCountsForNothing");
            Ask("не поесть утром", "Сил станет меньше, раны перестанут заживать. На второе голодное утро ослабнет и рука", "HungryHeroWeakensAndAMealBringsHimBack");
            Ask("поесть, когда голоден, но здоров", "Голод пройдёт сразу", "HungryHeroWeakensAndAMealBringsHimBack");
            Ask("голодать много дней", "От голода герой не умрёт, но драться будет вполсилы", "HungryHeroWeakensAndAMealBringsHimBack");
            Ask("бегать кругами, чтобы вылечиться", "Не выйдет: раны заживают только в покое, быстрее — у хижины, едой и повязками", "RecoveryRewardsRestAndConsumablesRatherThanRunning");
            Ask("нажать «Лечиться»", "Герой возьмёт самое слабое средство, которого хватит, и сбережёт дорогое", "HealButtonTakesWeakestThatIsEnough");

            Ask("выбрать «Тяжело» в новой игре", "В первое нападение мертвецов больше на треть, с четвёртого — вдвое. Посреди партии не меняется", "HardRaidsStayStrongerThroughTheWholeGame");
            Ask("выйти из тяжёлой партии и вернуться", "Она останется тяжёлой", "TheChoiceIsSavedAndOldSavesStayUsual");

            Part("День, ночь, победа");
            Ask("ждать темноты", "День длится двенадцать минут, потом ночь", "DayLastsTwelveMinutesThenNightFalls");
            Ask("не добить последнего мертвеца", "Рассвета не будет, сколько ни жди", "NightLastsUntilTheLastZombieFalls");
            Ask("позвать ночь раньше", "Через тридцать секунд стемнеет. Второй раз за день нельзя", "NightCanBeCalledEarlyOnce");
            Ask("дождаться тихой ночи", "Она пройдёт сама, но отбитым нападением не считается", "CalmNightPassesByItselfAndIsNotARepelledRaid");
            Ask("отбить двенадцать нападений", "Победа. Дальше можно играть, и нападения продолжат расти", "VictoryComesOnceAfterTheTwelfthRepelledRaid");
            Ask("узнать заранее, когда нападут", "Только по предупреждению вечером: раньше игра не выдаёт", "WarningDoesNotRevealHiddenRaidOrSpendAnything");
            Ask("надеяться на нападения каждую ночь", "Они случайны: то тихо, то две ночи подряд, но не три", "RaidsComeByChanceAndGrowByTenToTwentyPercent");
            Ask("выйти посреди ночи и загрузиться", "Ночь продолжится с того же места, враги не удвоятся", "LoadedNightContinuesToDawn");
            Ask("защищать только одну сторону", "Мертвецы придут с нескольких", "EveryNightComesFromSeveralSides");
            Ask("посмотреть на карту перед ночью", "Стрелки совпадут с тем, откуда правда придут", "SidesOfNightMatchTheWave");
            Ask("ждать тролля и огра в первые ночи", "Их не будет: великаны только в последних нападениях", "GiantsComeOnlyInTheLastNights");

            Part("Бой");
            Ask("отойти, пока мертвец замахивается", "Он промахнётся", "SteppingAwayMakesTheBlowMiss");
            Ask("обойти его медленным шагом вбок", "Не спасёт: он довернётся", "HeadIsWorthAimingAtAndASlowSideStepDoesNotSaveTheTarget");
            Ask("ударить мертвеца первым", "Простого собьёт, мутанта — нет", "HitInterruptsOrdinaryButNotMutant");
            Ask("бить латника в лоб", "Доспех съест часть удара. Сбоку и сзади — урон полный", "ArmorWorksFromFrontOnly");
            Ask("поднять щит", "Удар спереди почти не пройдёт, а сзади — целиком", "ShieldStopsMostOfFrontalDamageButNotFromBehind");
            Ask("держать щит против проклятых рыцарей", "Они обойдут сбоку", "KnightsWalkAroundRaisedShield");
            Ask("закрыться щитом, когда бьют сбоку", "Слева щит погасит 70 % удара, справа 45 %, со спины ничего; в лицо — 88 %", "TheShieldHoldsBestInFrontAndNotAtAllBehind");
            Ask("бить без остановки", "Пойдёт связка из четырёх ударов, а силы кончатся", "ComboUsesAllFourAttacks");
            Ask("ударить дальше, чем достаёт меч", "Промах", "StrikeRespectsReachAndArc");
            Ask("дать себя окружить", "Стая возьмёт в кольцо и ударит со всех сторон", "PackSurroundsHero");
            Ask("отрубиться от огра в толпе жителей", "Удар по земле достанет всех рядом", "OgreShakesEveryoneNearby");
            Ask("бить тролля без огня", "Раны на нём затянутся", "TrollMendsUnlessItBurns");
            Ask("заманить мертвеца на горящий костёр", "Загорится", "LitCampfireSetsTheDeadOnFire");
            Ask("ударить уже мёртвого", "Он лежит и ничего не делает, добычи больше не даст", "DeadZombieDoesNothing");
            Ask("ранить мертвеца издалека", "Пойдёт на стрелка, но не навсегда: потом вспомнит о сердце", "WoundedFromAfarHeGoesForTheShooterAndThenForgets");
            Ask("выманить осадного подальше от стен", "Не пойдёт: ему нужно сердце", "SiegeTypesAttackHeartRatherThanFollowDistantBait");

            Part("Лук, арбалет, баллиста");
            Ask("выстрелить без натяга", "Стрела упадёт близко", "FullDrawReachesFarAndWeakDrawDoesNot");
            Ask("натянуть лук до конца", "Ударит дальше и сильнее", "LongerPullHitsHarderAndEarlyReleaseStillShoots");
            Ask("опустить натянутый лук и не стрелять", "Стрела не потратится", "EarlyCancelledAndExpiredChargesDoNotConsume");
            Ask("промахнуться", "Стрела потрачена, ровно одна", "LocalCraftFireAndSaveSpendOneItemEvenOnMiss");
            Ask("стрелять болтами из лука", "Не выйдет: луку нужны стрелы, арбалету — болты", "AmmunitionIsSpecificAndOnlyPaidOnce");
            Ask("попасть в голову", "Урон больше", "HeadIsWorthAimingAtAndASlowSideStepDoesNotSaveTheTarget");
            Ask("стрелять, когда между вами дерево", "Стрела останется в стволе", "TrunkCatchesTheArrowInsteadOfTheEnemyBehindIt");
            Ask("оставить баллисту без людей", "Стреляет сама, но только вперёд", "EmptyBallistaTurnsAndFiresItselfOnlyForward");
            Ask("встать к баллисте самому", "Болты не нужны, бьёт сильнее", "BallistaFiresFromTheHandWithoutCarriedBolts");
            Ask("поставить башню без лучника", "Молчит", "EmptyTowerIsSilentRepairCostsAndDemolishRefunds");
            Ask("поставить десять башен на пять лучников", "Стреляют только пять", "FiveArchersManFiveOfTenTowersAndOnlyThoseShoot");
            Ask("стрелять с башни", "Часть мертвецов пойдёт ломать саму башню", "ShotFromTowerSomeAttackTheTowerButNotAll");
            Ask("лезть на башню сзади", "Лестница только с открытой стороны", "TowerRequiresTheOpenSideAndRestoresTheDeckThenEvacuates");
            Ask("стоять на башне, когда её ломают", "Герой успеет спуститься на землю", "TowerRequiresTheOpenSideAndRestoresTheDeckThenEvacuates");
            Ask("улучшить башню", "Стреляет чаще и первыми выбирает осадных", "AdvancedTowerRecognizesSiegeThreatAndFiresMoreOften");

            Part("Стены и мертвецы");
            Ask("оставить щель в частоколе", "Все пойдут в щель, а стену ломать не станут", "GapInPalisadeIsUsedInsteadOfBreaking");
            Ask("закрыть кольцо целиком", "Начнут ломать самую слабую секцию", "WeakestSectionIsChosen");
            Ask("закрыть кольцо и уйти спать", "Проломят", "ClosedPalisadeForcesZombieToBreakIt");
            Ask("открыть ворота ночью", "Войдут через ворота", "CachedOpenGateIsNotAnObstacleAndCanBlockAgainWhenClosed");
            Ask("открыть ворота, пока по ним бьют", "Удар пропадёт, мертвец пройдёт внутрь", "OpenedDuringSwingStopsTheGateStrikeAndMovesOn");
            Ask("сделать обход очень длинным", "Вместе проломят стену: так ближе", "LongWayRoundIsWorseThanBreakingTheWallTogether");
            Ask("поставить каменную стену вместо частокола", "Через камень мертвецам не перелезть, а прочность вчетверо больше", "StoneWallIsBuiltAtOnceWithoutTheHeart");
            Ask("прыгнуть через ограду", "Получится. Через частокол — нет", "JumpClearsFenceButNotPalisade");
            Ask("положить в оберег кристалл", "За ночь уйдёт один кристалл, сердцу достаётся меньше. Два оберега не складываются", "WardConsumesOnceAndDoesNotStack");

            Part("Стройка");
            Ask("строить в воде, на дереве или в деревне", "Нельзя, и игра скажет почему", "ForbiddenGroundIsRejected");
            Ask("нажать «Построить» дважды", "Материалы уйдут один раз", "PreviewSpendsNothingAndConfirmSpendsOnce");
            Ask("просто посмотреть, как встанет постройка", "Ничего не потратится", "PreviewSpendsNothingAndConfirmSpendsOnce");
            Ask("не хватает одного бревна", "Не построит и не возьмёт остальное", "PriceIsPaidWhollyOrNotAtAll");
            Ask("не хватает материалов, но есть рынок и золото", "Недостающее купят", "MissingMaterialsAreBoughtForGoldWhenThereIsAMarket");
            Ask("отменить план", "Материалы вернутся", "CancelledPlanReturnsMaterials");
            Ask("перенести постройку", "Уровень, прочность и вещи останутся", "BuildingMovesWithLevelHealthAndContent");
            Ask("перенести дом с мебелью", "Мебель переедет с ним", "FurnitureFollowsHutAndFallsWithIt");
            Ask("строить на траве и кустах", "Растения под постройкой уберутся", "GrassUnderBuildingsIsHidden");
            Ask("поставить план там, где стоит житель", "Он отойдёт", "VillagerStepsAsideForBuilding");
            Ask("улучшить сундук с вещами", "Вещи останутся, места станет больше", "UpgradedChestKeepsItemsAndExpandsInPlace");
            Ask("улучшать постройку издалека", "Нельзя: подойди", "UpgradeRespectsDistanceHealthAndFunds");
            Ask("улучшить одну стену из многих", "Можно улучшить разом все такие же", "SameWallsUpgradeTogetherFromADistance");
            Ask("не улучшать сердце", "Остальные постройки упрутся в третий уровень", "HeartHoldsThreeLevelsOfEverythingPerItsOwn");

            Part("Лес, камень, вода");
            Ask("рубить дерево мечом", "Получится, но топором быстрее", "BestToolIsChosenForTarget");
            Ask("бросить рубить на половине", "Щепа уже твоя, а дерево помнит зарубку", "EveryHitGivesSomethingFromThickTree");
            Ask("срубить толстое дерево", "Дольше, но и дерева больше", "ThickTreesTakeLongerAndGiveMore");
            Ask("срубить дерево и уйти", "Останется пень, потом исчезнет", "StumpsRotAwayAndFreeThePlace");
            Ask("строить на месте пня", "Только когда пень уйдёт", "FelledTreeFreesGroundOnlyAfterStumpIsGone");
            Ask("бить камень мечом", "Сломается, но киркой быстрее", "EveryRockCanBeBrokenWithSwordButPickaxeIsFaster");
            Ask("бить камень киркой", "В каждом третьем найдётся железо", "PickaxeFindsIronInEveryThirdRock");
            Ask("набирать воду в море", "Нельзя: солёная. Только в ручье и колодце", "StreamGivesWaterAndSeaDoesNot");
            Ask("перейти ручей где попало", "Глубоко. Иди по броду или мосту", "StreamIsTooDeepAwayFromFord");
            Ask("обыскать один сундук дважды", "Добыча не появится снова", "TakenLootNeverComesBackAndLeftoverStays");
            Ask("взять не всё", "Остальное подождёт", "TakenLootNeverComesBackAndLeftoverStays");
            Ask("поставить рудник", "Днём сам копает железо и камень, ночью стоит", "MineProducesOnlyDuringDayAndPersistsProgress");
            Ask("не забирать руду из рудника", "Наполнится и остановится, лишнего не потеряет", "FullCartNeverLosesOrDuplicatesOre");
            Ask("поставить вершу у воды", "Рыба ловится сама, пока верша не полна", "FishTrapStandsAtWaterFillsUpAndStops");

            Part("Еда и костёр");
            Ask("положить мясо в костёр без дров", "Подождёт, ничего не пропадёт", "CampfireCooksWaitsWithoutWoodAndLosesNothing");
            Ask("оставить дрова и мясо в костре", "Жители их не возьмут", "SettlementNeverSpendsWoodOrFoodFromTheFire");
            Ask("не поливать огород", "Урожай вырастет сам, но вдвое меньше, чем с водой и фермером", "FarmerNeedsFarmAndWaterDoublesHarvest");
            Ask("не собрать спелый урожай", "Утром он сам уйдёт в запасы", "MorningGivesWhatHasGrown");
            Ask("собрать огород дважды", "Второй раз нечего", "GuestReapsTheRipeGardenOnce");

            Part("Жители");
            Ask("не кормить жителей один день", "Работают вдвое медленнее", "MorningMealsComeFromStoresAndHungerSlowsWork");
            Ask("не кормить их второй день", "Предупредят: ещё один голодный день — и уйдут", "UnfedPeopleWarnThenLeaveButFoodStopsThem");
            Ask("не кормить их третий день", "Уйдут пешком, по двое за утро", "UnfedPeopleWarnThenLeaveButFoodStopsThem");
            Ask("накормить того, кто уже уходит", "Вернётся к работе", "UnfedPeopleWarnThenLeaveButFoodStopsThem");
            Ask("дать только еду, без воды", "Житель останется голодным, а еда не пропадёт", "RepeatedJobReconsiderationWithoutWaterCannotWasteFood");
            Ask("не строить хижины", "Новые люди не придут: им негде спать", "RefugeesComeOnlyForFreeBedsAndFood");
            Ask("построить хижины, но не запасти еды", "Беженцы тоже не придут", "RefugeesComeOnlyForFreeBedsAndFood");
            Ask("не давать жителю работу", "Он сам найдёт, что нужнее", "HelperFindsWorkByNeed");
            Ask("поставить двух лесорубов", "Каждый возьмёт своё дерево", "TwoWoodcuttersNeverShareTree");
            Ask("вырубить всё рядом", "Жители пойдут дальше", "SearchGrowsWhenNearbyIsExhausted");
            Ask("не построить сундук", "Дерево сложат у сердца", "WoodWaitsAtHeartWithoutChest");
            Ask("смешать всё в одном сундуке", "Жители разложат по своим местам", "VillagersKeepEveryKindInItsOwnPlace");
            Ask("не строить самому, а расставить планы", "Поставит строитель", "BuilderRaisesPlansAndSpendsOnce");
            Ask("не чинить стены", "Починит строитель, если есть материалы", "BuilderMendsAndRebuildsRuins");
            Ask("отправить строителя слишком далеко", "Сегодня не пойдёт: не успеет вернуться", "BuilderDoesNotLeaveForPlaceTooFarForToday");
            Ask("выйти к мертвецу с лесорубом", "Лесоруб бросит дело и побежит домой", "CivilianRunsFromZombie");
            Ask("загнать жителя в угол", "Ударит в ответ", "CorneredVillagerHitsBackButOtherwiseRuns");
            Ask("оставить жителей на улице к ночи", "Сами уйдут в дома", "DuskInterruptsWork");
            Ask("допустить, чтобы жителя ранили", "Ляжет и встанет только на рассвете", "WoundedGetsUpAtDawnAndNobodyDies");
            Ask("не ставить в дом кровати", "Жители сделают их сами", "ResidentsFurnishTheirHome");
            Ask("самому обставить дом", "Не выйдет: внутри обустраиваются жильцы", "OnlyResidentsFurnishTheHome");
            Ask("не забирать спрятавшихся людей в Старом Броде", "Будут прятаться, пока не позовёшь", "CallNeedsHeartDaylightAndBeds");
            Ask("позвать человека, когда спать негде", "Он не пойдёт", "CallNeedsHeartDaylightAndBeds");

            Part("Войско");
            Ask("не построить военный лагерь", "Лучников и мечников не будет, башни промолчат", "EmptyTowerIsSilentRepairCostsAndDemolishRefunds");
            Ask("послать в лагерь больше людей, чем мест", "Лишних не возьмут", "CampHoldsExactlyItsCapacity");
            Ask("построить третий лагерь", "Нельзя: хватит двух", "TwoCampsAtAnyHeartAndThirdNever");
            Ask("потерять лагерь", "Ученики пойдут домой, бойцы — в другой лагерь", "LostCampSendsPupilsHomeAndSoldiersToTheOther");
            Ask("приказать мечникам идти за тобой", "Пойдут. Прикажешь стеречь — встанут", "SwordsmenObeyTheOrder");
            Ask("не приказывать ничего", "Ночью встанут у сердца", "ArmyDefendsTheHeartAtNight");
            Ask("держать лучников на башнях, когда тихо", "Спустятся сами", "ArchersComeDownWhenItIsQuiet");
            Ask("заставить солдата рубить лес", "Он откажется: мирные работы не для бойцов", "OrdinaryJobsNeverTouchSoldiers");

            Part("Конь и телега");
            Ask("подойти к дикой лошади шагом", "Подпустит. Побежишь — ускачет", "RunnerScaresItAndWalkerDoesNot");
            Ask("угостить её три раза", "Станет твоей", "ThreeTreatsMakeItYours");
            Ask("приручать без еды", "Можно, но нужно терпение", "WithoutFoodItTakesPatience");
            Ask("не построить конюшню", "Конь услышит зов только поблизости", "WithoutStableHearsOnlyNearby");
            Ask("построить конюшню", "Придёт с любого края", "ComesFromTheStableToEveryCorner");
            Ask("погибнуть верхом", "Герой упадёт с седла", "DeathThrowsTheHeroOffTheSaddle");
            Ask("рубить с седла", "Меч достанет только со своей стороны", "SaddleStrikeReachesOnlyItsOwnSide");
            Ask("скакать на толпу", "Разгон сбивает простых, а тяжёлые остановят коня", "ChargeKnocksDownAndHeavyOnesStopTheHorse");
            Ask("встать конём в толпе", "Не выпустят, пока не разгонишься", "CrowdHoldsTheHorseUntilItCharges");
            Ask("бить всадника мертвецом", "Достанет и через коня", "ZombieReachesTheRiderThroughTheHorse");
            Ask("открыть с седла сундук", "Нет: верхом достаёшь только до ворот", "SaddleReachesOnlyGates");
            Ask("запрячь коня в телегу", "Телега поедет следом, груз и люди внутри", "CartIsMadeHitchedLoadedAndFollowsTheHorse");
            Ask("оставить коня на ночь в поле", "Вечером он сам уйдёт домой", "GoesHomeByItselfInTheEvening");

            Part("Королевства и торговля");
            Ask("не построить рынок", "Торговцы проедут мимо", "TraderComesBuysAtTheMarketPaysAndLeavesBeforeNight");
            Ask("выставить товар на рынке", "Приезжий купит, заплатит и уедет до ночи", "TraderComesBuysAtTheMarketPaysAndLeavesBeforeNight");
            Ask("скупить всё у одного королевства", "Цена вырастет: товара стало мало", "PricesFollowStockAndNeverPrintMoney");
            Ask("покупать и тут же продавать", "Останешься в убытке", "PricesFollowStockAndNeverPrintMoney");
            Ask("покупать без золота или места", "Сделки не будет, ничего не пропадёт", "NoMoneyOrNoRoomIsAtomic");
            Ask("не торговать вовсе", "Королевства живут и торгуют друг с другом сами", "RealmsLiveAndTradeWithoutTheHero");
            Ask("подружиться с королевством и забросить торговлю", "Дружба остывает понемногу: сперва пропадут подарки, потом и скидка", "FriendshipFadesWithoutTrade");
            Ask("нанять людей без повозки", "Не поедут: нужна повозка", "SettlersRideHomeAndVillagersMoveToAnotherKingdom");
            Ask("отвезти жителей в чужой город", "Останутся жить там", "SettlersRideHomeAndVillagersMoveToAnotherKingdom");
            Ask("покупать на рынке с полной сумкой", "Если рядом стоит телега, купленное ляжет в неё", "BoughtGoodsGoToTheCartNearby");
            Ask("прийти к правителю", "Он примет, посмотрит на твои дела, но торговать на троне не станет", "ThroneRequiresSightAndOffersAudienceNotTrade");

            Part("Места на острове");
            Ask("подойти к логову", "Мертвецы встанут один за другим", "TheyRiseOneAfterAnotherWhenTheHeroComesClose");
            Ask("убежать от них", "Далеко не погонятся и лягут снова", "TheyDoNotChaseFarAndLieDownAgain");
            Ask("пробежать мимо логова", "Бег слышно дальше, чем тихий шаг", "RunningIsHeardFromFartherThanSneaking");
            Ask("застрелить спящего", "Остальные не проснутся", "AnArrowKillsASleeperWithoutWakingTheOthers");
            Ask("зачистить место", "Клад твой один раз", "AClearedSiteGivesItsTroveOnceAndStaysCleared");
            Ask("вернуться туда через много дней", "Мертвецы могут прийти снова, но не туда, где стоит твоё поселение", "TheDeadReturnLaterButNotWhereTheSettlementStands");
            Ask("уйти, не добив", "Место запомнит, кто остался", "WhoIsLeftIsRememberedWhenTheHeroLeavesAndInTheSave");
            Ask("пойти к дальним местам поздно", "Отряд там будет сильнее", "HarderPlacesAndLaterDaysHaveStrongerBands");

            Part("Погода и время года");
            Ask("играть долго", "Весна, лето, осень и зима сменят друг друга", "SeasonsFollowOneAnother");
            Ask("ждать снега летом", "Не выпадет: у каждого времени года своя погода", "EverySeasonHasItsWeather");
            Ask("ждать светлячков в холод", "Их не будет: только тёплой ночью", "FirefliesGlowOnlyOnWarmNights");

            Part("Вдвоём");
            Ask("погибнуть без друга, но с сердцем", "Встанешь у сердца, но с каждой гибелью за ночь ждать дольше", "FallenHeroLeavesHalfOfHisSuppliesAndReturnsSlowerEachTime");
            Ask("погибнуть, когда рядом живой друг", "Через несколько секунд встанешь рядом с ним, даже без сердца", "TheFallenRisesNextToALivingFriendEvenWithoutAHeart");
            Ask("рубить одно дерево вдвоём", "Срубится один раз и добыча не удвоится", "BothPlayersFinishTheSameRockOnlyOnce");
            Ask("открыть один клад вдвоём", "Достанется одному", "NewLootIsUniqueAndCannotBeCollectedTwice");
            Ask("гость найдёт чертёж", "Он откроется обоим и не удвоится", "GuestBlueprintIsSharedAndCannotBeDuplicated");
            Ask("гость уйдёт и вернётся", "Сумка останется прежней", "GuestComesBackWithTheSameBagAndHostSaveKeepsIt");
            Ask("гость захочет позвать ночь", "Это решает хозяин мира", "GuestCannotCallNightAndHostNoticeRemainsReadable");
            Ask("сесть на одного коня вдвоём", "Конь везёт одного", "HorseCarriesOnlyOne");
            Ask("у друга старая версия игры", "Не пустит и скажет почему", "MismatchedMapIsRefusedBeforeGuestEnters");
            Ask("связь станет плохой", "Друг всё равно двигается и слышен", "WeakNetworkKeepsTheFriendMovingAndTalking");
            Ask("хозяин выйдет и вернётся", "Комната останется его", "HostReturnsToHisRoom");
            Ask("не дать игре микрофон", "Друг увидит, почему тебя не слышно", "FriendLearnsWhyTheMicrophoneIsSilent");
            Ask("дракон прилетит к двоим", "Он один и тот же, сбить может любой", "DragonIsTheSameForBothAndTheGuestCanShootItDown");

            Part("Сохранения");
            Ask("выключить телефон посреди дела", "Вернёшься туда же: всё сохранено", "SaveRestoresEverythingExactly");
            Ask("сохранение повредится", "Откроется предыдущее", "DamagedFileFallsBackToPreviousSave");
            Ask("загружаться снова и снова", "Вещи не удвоятся", "LoadingDoesNotDuplicateAnything");
            Ask("открыть партию из старой версии", "Откроется", "SavesOfReleasedVersionsStillOpen");
            Ask("загрузиться внутри дома", "Герой не застрянет", "ReloadInsideHouseDoesNotTrapSurvivor");
        }
    }
}
