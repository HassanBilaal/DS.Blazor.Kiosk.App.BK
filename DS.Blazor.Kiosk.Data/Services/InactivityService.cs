namespace DS.Blazor.Kiosk.Data.Services
{
    public class InactivityService
    {
        private DateTime _lastActivityTime = DateTime.UtcNow;
        private bool _isTracking = false;
        private readonly Dictionary<string, int> _timeouts = new();

        public void Start()
        {
            _isTracking = true;
            _lastActivityTime = DateTime.UtcNow;
        }

        public void Reset()
        {
            if (_isTracking)
                _lastActivityTime = DateTime.UtcNow;

            //Console.WriteLine("User is active again");
        }

        public int GetIdleSeconds()
        {
            return _isTracking ? (int)(DateTime.UtcNow - _lastActivityTime).TotalSeconds : 0;
        }

        public bool IsTracking => _isTracking;

        public void SetTimeout(string key, int seconds)
        {
            _timeouts[key] = seconds;
        }

        public int GetTimeout(string key, int defaultValue = 0)
        {
            return _timeouts.TryGetValue(key, out var value) ? value : defaultValue;
        }

    }
}
