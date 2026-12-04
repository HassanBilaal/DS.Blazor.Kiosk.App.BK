using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class TranslationService
    {
        private readonly HttpClient _http;
        private Dictionary<string, string> _translations = new();

        public string CurrentLanguage { get; private set; } = "en";

        public event Action? OnChange;

        public TranslationService(HttpClient http)
        {
            _http = http;
        }

        public async Task SetLanguage(string lang)
        {
            CurrentLanguage = lang;
            var json = await _http.GetFromJsonAsync<Dictionary<string, string>>($"Languages/{lang}.json");
            _translations = json ?? new Dictionary<string, string>();
            NotifyStateChanged();
        }

        public string this[string key] => _translations.TryGetValue(key, out var val) ? val : key;

        private void NotifyStateChanged() => OnChange?.Invoke();
    }
}
