using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Managers
{
    /// <summary>
    /// Connects one Google Play BillingClient once and hands every caller the same
    /// answer.
    ///
    /// StartConnection/EndConnection are meant to be paired once per client
    /// lifetime, not re-invoked on every purchase attempt, and Google answers a
    /// second StartConnection made while one is outstanding with DeveloperError
    /// ("Client is already in the process of connecting to billing service"). So
    /// connect once and reuse; a disconnect clears the flag so a later call
    /// reconnects instead of trusting a dead connection.
    ///
    /// The wait has a timeout, because the callbacks are the only way a connection
    /// ever completes: if Play's service never answers (killed process, ANR, a
    /// buggy OEM billing service) the purchase flow would otherwise wait forever.
    /// A timeout is deliberately NOT giving up on the attempt: there is no API to
    /// cancel a StartConnection, so it can still resolve late. The pending attempt
    /// stays in place, and a caller that retries right after a timeout joins it
    /// instead of starting a second one.
    /// </summary>
    internal sealed class BillingConnection
    {
        readonly string m_Name;
        readonly Action<Action<bool>> m_Start;

        bool m_Connected;
        TaskCompletionSource<bool> m_Pending;

        /// <param name="name">Used in log lines.</param>
        /// <param name="start">
        /// Starts the connection and calls back with true once it is up, false if
        /// setup fails or the service later disconnects.
        /// </param>
        internal BillingConnection(string name, Action<Action<bool>> start)
        {
            m_Name = name;
            m_Start = start;
        }

        internal async Task<bool> EnsureAsync(int timeoutMs)
        {
            if (m_Connected) return true;

            if (m_Pending == null)
            {
                var attempt = new TaskCompletionSource<bool>();
                m_Pending = attempt;
                try
                {
                    m_Start(connected =>
                    {
                        m_Connected = connected;
                        if (m_Pending == attempt) m_Pending = null;
                        attempt.TrySetResult(connected);
                    });
                }
                catch (Exception e)
                {
                    // Java threw before any callback could fire. Left in place, this
                    // attempt would never complete and every later call would time out.
                    Debug.LogException(e);
                    if (m_Pending == attempt) m_Pending = null;
                    return false;
                }
            }

            // Captured locally: a callback that fires while we're awaiting clears
            // the field, but the Task this method is waiting on is unaffected.
            var pending = m_Pending;
            if (pending == null)
            {
                // A callback already resolved synchronously before this line.
                return m_Connected;
            }

            if (await Task.WhenAny(pending.Task, Task.Delay(timeoutMs)) != pending.Task)
            {
                Debug.LogWarning($"[Billing] Timed out waiting for Google Play to connect ({m_Name}); the attempt is still pending.");
                return false;
            }

            return await pending.Task;
        }
    }
}
