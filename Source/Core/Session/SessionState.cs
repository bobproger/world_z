using System;

namespace Shashki.Core;

public enum SessionPhase
{
    Boot, Menu, Loading, Countdown, Running, Paused, Crashed, Results,
}

/// <summary>Состояние сессии для остальных систем (только чтение).</summary>
public interface ISessionState
{
    SessionPhase Phase { get; }
    /// <summary>Идёт ли симуляция: только отсчёт, заезд и авария двигают время.</summary>
    bool SimulationActive { get; }
}

/// <summary>
/// Конечный автомат заезда. Разрешённые переходы заданы таблицей; недопустимый переход — ошибка, а не молчаливый пропуск.
/// </summary>
public sealed class SessionStateMachine : ISessionState
{
    private static readonly bool[,] Allowed = BuildTable();
    private SessionPhase _resume;

    public SessionPhase Phase { get; private set; } = SessionPhase.Boot;
    /// <summary>Фаза, в которую вернёт снятие паузы.</summary>
    public SessionPhase ResumePhase => _resume;
    public bool SimulationActive => Phase == SessionPhase.Countdown || Phase == SessionPhase.Running || Phase == SessionPhase.Crashed;

    /// <summary>Аргументы: откуда, куда.</summary>
    public event Action<SessionPhase, SessionPhase> Changed;

    private static bool[,] BuildTable()
    {
        int n = Enum.GetValues<SessionPhase>().Length;
        var t = new bool[n, n];
        void Allow(SessionPhase from, params SessionPhase[] to)
        {
            foreach (var x in to)
                t[(int)from, (int)x] = true;
        }
        Allow(SessionPhase.Boot, SessionPhase.Menu);
        Allow(SessionPhase.Menu, SessionPhase.Loading);
        Allow(SessionPhase.Loading, SessionPhase.Countdown, SessionPhase.Menu);
        Allow(SessionPhase.Countdown, SessionPhase.Running, SessionPhase.Paused, SessionPhase.Menu);
        Allow(SessionPhase.Running, SessionPhase.Paused, SessionPhase.Crashed, SessionPhase.Results);
        Allow(SessionPhase.Paused, SessionPhase.Countdown, SessionPhase.Running, SessionPhase.Crashed,
            SessionPhase.Loading, SessionPhase.Results, SessionPhase.Menu);
        Allow(SessionPhase.Crashed, SessionPhase.Paused, SessionPhase.Results);
        Allow(SessionPhase.Results, SessionPhase.Loading, SessionPhase.Menu);
        return t;
    }

    public bool CanGo(SessionPhase to) => Allowed[(int)Phase, (int)to];

    public void Go(SessionPhase to)
    {
        if (!CanGo(to))
            throw new InvalidOperationException($"Недопустимый переход сессии: {Phase} → {to}.");
        var from = Phase;
        Phase = to;
        Changed?.Invoke(from, to);
    }

    /// <summary>Пауза из любой фазы, где идёт симуляция. Повторный вызов безопасен. Возвращает true, если пауза включена этим вызовом.</summary>
    public bool Pause()
    {
        if (!SimulationActive)
            return false;
        _resume = Phase;
        Go(SessionPhase.Paused);
        return true;
    }

    public bool Resume()
    {
        if (Phase != SessionPhase.Paused)
            return false;
        Go(_resume);
        return true;
    }
}
