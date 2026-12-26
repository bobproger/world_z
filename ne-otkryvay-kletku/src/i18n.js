'use strict';
// On-screen text. Russian strings in the scenes are the keys; ?lang=en swaps them.
const LANG=new URLSearchParams(location.search).get('lang')||'ru';
const EN={
'НЕ ОТКРЫВАЙ':"DON'T OPEN",'КЛЕТКУ':'THE CAGE','СЕРИЯ 1':'EPISODE 1','ПРОДОЛЖЕНИЕ СЛЕДУЕТ...':'TO BE CONTINUED...',
'УЧЁНЫЙ':'SCIENTIST','РУКОВОДИТЕЛЬ':'DIRECTOR','ОБЪЕКТ №006':'OBJECT 006',
'ВНИМАНИЕ!\nКЛЕТКУ\nНЕ ОТКРЫВАТЬ':'WARNING!\nDO NOT\nOPEN CAGE','СЕКТОР Б':'SECTOR B','АРХИВ':'ARCHIVE','НЕ ШУМЕТЬ':'KEEP QUIET','ВЫХОДА НЕТ':'NO EXIT','БЛОК 006':'BLOCK 006','ЩИТ':'POWER',
'ПРОПУСК':'ID PASS','СОТРУДНИК':'EMPLOYEE','№6':'#6','ДОПУСК':'CLEARANCE','УРОВЕНЬ 1':'LEVEL 1','СЕКРЕТНАЯ':'SECRET','ЛАБОРАТОРИЯ':'LABORATORY','ПРИНЯТ':'HIRED',
'№006':'#006','СЕКРЕТНО':'TOP SECRET','СМОТРИТЕЛИ КЛЕТКИ':'CAGE KEEPERS','ПРОПАЛ':'MISSING','НОВЫЙ':'NEW','№1':'#1','№2':'#2','№3':'#3','№4':'#4','№5':'#5',
'БЛОК А':'BLOCK A','КОРИДОР':'HALLWAY','СКЛАД':'STORAGE','КАМЕРА 006':'CHAMBER 006','КАМЕРА 01':'CAMERA 01','КАМЕРА 02':'CAMERA 02','КАМЕРА 03':'CAMERA 03','КАМЕРА 04':'CAMERA 04','ТЫ':'YOU',
'КАМЕРЫ\nНАБЛЮДЕНИЯ':'SECURITY\nCAMERAS','КАМЕРЫ':'CAMERAS','ВКЛ':'ON','ОТКЛ':'OFF','ЗАМОК №006':'LOCK 006','ЗАКРЫТ':'LOCKED','ОТКРЫТ':'OPEN','ОБЪЕКТ НЕ НАЙДЕН':'OBJECT NOT FOUND','ЗАМОК: ОТКРЫТ':'LOCK: OPEN',
};
const _miss=new Set();
function tr(s){if(LANG==='ru')return s;const r=EN[s]??s;if(/[А-Яа-яЁё№]/.test(r)&&!_miss.has(r)){_miss.add(r);console.log('UNTRANSLATED: '+r)}return r}
