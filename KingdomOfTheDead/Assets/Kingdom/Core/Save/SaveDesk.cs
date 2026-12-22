using System;
using System.IO;
using System.Threading.Tasks;

namespace Kotd.Core
{
    /// <summary>
    /// Сохранения одной игры: текущее и вечернее. Состояние снимается сразу, а на диск пишется в фоне:
    /// сброс на флеш-память раз в минуту иначе был бы виден как рывок.
    /// </summary>
    public sealed class SaveDesk
    {
        readonly SaveStore _main, _evening;
        readonly GameConfig _config;
        readonly PlanningGrid _grid;
        readonly object _lock = new object();
        long _order, _written;
        /// <summary>Ошибка фоновой записи: место кончилось, нет прав.</summary>
        public Action<Exception> Failed;

        public SaveDesk(string directory, GameConfig config, PlanningGrid grid)
        {
            _main = new SaveStore(directory);
            _evening = new SaveStore(directory, "evening");
            _config = config;
            _grid = grid;
        }

        public bool Exists { get { lock (_lock) return _main.Exists; } }

        /// <summary>Записать и дождаться. false — не получилось, причина в problem.</summary>
        public bool Save(GameSession s, out string problem)
        {
            problem = null;
            try { Write(SaveCodec.Encode(s), ++_order); return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { problem = e.Message; return false; }
        }

        public Task SaveLater(GameSession s) => Later(SaveCodec.Encode(s), ++_order);

        /// <summary>Точка возврата после поражения: последний вечер, когда к ночи ещё можно подготовиться.</summary>
        public Task SaveEvening(GameSession s)
        {
            string body = SaveCodec.Encode(s);
            return Task.Run(() => Guard(() => { lock (_lock) _evening.Write(body); }));
        }

        Task Later(string body, long order) => Task.Run(() => Guard(() => Write(body, order)));

        void Guard(Action action) { try { action(); } catch (Exception e) { Failed?.Invoke(e); } }

        void Write(string body, long order)
        {
            lock (_lock)
            {
                // Фоновая запись могла начаться раньше ручной, а дойти позже: старое состояние не затирает новое.
                if (order < _written) return;
                _main.Write(body);
                _written = order;
            }
        }

        /// <summary>Загружает самое свежее исправное сохранение. false и пустой problem — сохранений нет.</summary>
        public bool Load(out GameSession session, out string problem)
        {
            session = null;
            problem = null;
            lock (_lock)
            {
                if (!_main.Exists) return false;
                if (_main.TryLoad(out string body, out _) && Read(body, out session, out problem)) return true;
                if (_main.TryLoadBackup(out body) && Read(body, out session, out string second)) return true;
                problem ??= "файл повреждён";
                return false;
            }
        }

        bool Read(string body, out GameSession session, out string problem)
        {
            session = null;
            problem = null;
            // Чужой или испорченный файл не должен ронять меню, какой бы ни была ошибка разбора.
            try { session = SaveCodec.Decode(body, _config, _grid); return true; }
            catch (Exception e) { problem = e.Message; return false; }
        }

        /// <summary>
        /// Поражение: игра продолжится с вечера перед проигранной ночью. Без вечерней записи продолжать нечего.
        /// Все записи, начатые до этого, отменяются.
        /// </summary>
        public bool ReturnToEvening()
        {
            lock (_lock)
            {
                _written = ++_order;
                if (_evening.TryLoad(out string body, out _)) { _main.Write(body); return true; }
                _main.Delete();
                return false;
            }
        }

        public void Clear()
        {
            lock (_lock) { _written = ++_order; _main.Delete(); _evening.Delete(); }
        }
    }
}
