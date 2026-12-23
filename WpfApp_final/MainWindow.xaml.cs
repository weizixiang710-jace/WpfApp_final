using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Xml.Linq;

namespace WpfApp_final
{
    public partial class MainWindow : Window
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        private const string CpcLatestXmlUrl = "https://vipmbr.cpc.com.tw/CPCSTN/ListPriceWebService.asmx/getCPCMainProdListPrice_XML";

        private List<CpcOilItem> _latestOilItems = new();

        private Dictionary<string, decimal> _currentPrices = new()
        {
            { "92", 0m },
            { "95", 0m },
            { "98", 0m },
            { "Diesel", 0m }
        };

        private string _selectedFuelKey = "92";

        public MainWindow()
        {
            InitializeComponent();
            Loaded += async (s, e) => await LoadAllDataAsync();
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int tabIndex))
            {
                MainTabControl.SelectedIndex = tabIndex;

                var buttons = new[] { BtnNavDashboard, BtnNavCalculator, BtnNavTax };
                foreach (var b in buttons)
                {
                    b.Background = Brushes.Transparent;
                    b.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A0A0B8"));
                }
                btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D44"));
                btn.Foreground = Brushes.White;
            }
        }

        private void OilCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border card && card.Tag is string fuelKey)
            {
                _selectedFuelKey = fuelKey;

                Card92.BorderBrush = Brushes.Transparent;
                Card95.BorderBrush = Brushes.Transparent;
                Card98.BorderBrush = Brushes.Transparent;
                CardDiesel.BorderBrush = Brushes.Transparent;

                string colorHex = fuelKey switch
                {
                    "92" => "#3B82F6",
                    "95" => "#EAB308",
                    "98" => "#EF4444",
                    _ => "#22C55E"
                };
                card.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex));

                string label = fuelKey switch
                {
                    "92" => "92 無鉛汽油",
                    "95" => "95 無鉛汽油",
                    "98" => "98 無鉛汽油",
                    _ => "超級柴油"
                };
                TxtChartTitle.Text = $"近一個月油價趨勢 — {label}";
            }
        }

        private async void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadAllDataAsync();
        }

        private async Task LoadAllDataAsync()
        {
            BtnRefresh.IsEnabled = false;
            BtnRefresh.Content = "更新中...";

            try
            {
                var latestTask = FetchLatestCpcPricesXmlAsync();
                var historyTask = FetchHistoryPricesAsync();

                await Task.WhenAll(latestTask, historyTask);

                var latestList = latestTask.Result;
                var historyList = historyTask.Result;

                _latestOilItems = latestList;

                UpdatePriceCards(latestList);
                UpdateHistoryPreview(historyList, latestList);
                UpdateCalculator();
                UpdateTaxAnalysis();

                TxtLastUpdated.Text = $"最後更新：{DateTime.Now:HH:mm:ss}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"讀取資料時發生錯誤：\n{ex.Message}", "連線提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                BtnRefresh.IsEnabled = true;
                BtnRefresh.Content = "↻ 重新整理";
            }
        }

        private async Task<List<CpcOilItem>> FetchLatestCpcPricesXmlAsync()
        {
            string xmlString = await _httpClient.GetStringAsync(CpcLatestXmlUrl);
            XDocument doc = XDocument.Parse(xmlString);

            var result = new List<CpcOilItem>();

            var tables = doc.Descendants().Where(e => e.Name.LocalName == "Table");
            foreach (var table in tables)
            {
                string name = table.Elements().FirstOrDefault(e => e.Name.LocalName == "產品名稱")?.Value?.Trim() ?? string.Empty;
                string priceStr = table.Elements().FirstOrDefault(e => e.Name.LocalName == "參考牌價_金額")?.Value?.Trim() ?? "0";
                string vatStr = table.Elements().FirstOrDefault(e => e.Name.LocalName == "營業稅_稅捐")?.Value?.Trim() ?? "0";
                string exciseStr = table.Elements().FirstOrDefault(e => e.Name.LocalName == "貨物稅")?.Value?.Trim() ?? "0";
                string dateStr = table.Elements().FirstOrDefault(e => e.Name.LocalName == "牌價生效日期")?.Value?.Trim() ?? string.Empty;
                string unit = table.Elements().FirstOrDefault(e => e.Name.LocalName == "計價單位")?.Value?.Trim() ?? string.Empty;

                if (!string.IsNullOrEmpty(name) && decimal.TryParse(priceStr, out decimal price))
                {
                    decimal.TryParse(vatStr, out decimal vatTax);
                    decimal.TryParse(exciseStr, out decimal exciseTax);

                    result.Add(new CpcOilItem
                    {
                        ProductName = name,
                        Price = price,
                        VatTax = vatTax,
                        ExciseTax = exciseTax,
                        EffectiveDate = dateStr,
                        Unit = unit
                    });
                }
            }

            return result;
        }

        private Task<List<OilHistoryPoint>> FetchHistoryPricesAsync()
        {
            return Task.FromResult(new List<OilHistoryPoint>());
        }

        private void UpdatePriceCards(List<CpcOilItem> items)
        {
            var item92 = items.FirstOrDefault(x => x.ProductName.Contains("92無鉛") || x.ProductName.Contains("92 無鉛"));
            var item95 = items.FirstOrDefault(x => x.ProductName.Contains("95無鉛") || x.ProductName.Contains("95 無鉛"));
            var item98 = items.FirstOrDefault(x => x.ProductName.Contains("98無鉛") || x.ProductName.Contains("98 無鉛"));
            var itemDiesel = items.FirstOrDefault(x => x.ProductName.Contains("超級柴油"));

            if (item92 != null) { _currentPrices["92"] = item92.Price; TxtPrice92.Text = item92.Price.ToString("0.0"); }
            if (item95 != null) { _currentPrices["95"] = item95.Price; TxtPrice95.Text = item95.Price.ToString("0.0"); }
            if (item98 != null) { _currentPrices["98"] = item98.Price; TxtPrice98.Text = item98.Price.ToString("0.0"); }
            if (itemDiesel != null) { _currentPrices["Diesel"] = itemDiesel.Price; TxtPriceDiesel.Text = itemDiesel.Price.ToString("0.0"); }

            string effectiveDate = item92?.EffectiveDate ?? DateTime.Now.ToString("yyyy/MM/dd");
            TxtEffectiveDate.Text = $"生效日期：{effectiveDate}";

            TxtDiff92.Text = "— 本期最新牌價";
            TxtDiff95.Text = "— 本期最新牌價";
            TxtDiff98.Text = "— 本期最新牌價";
            TxtDiffDiesel.Text = "— 本期最新牌價";
        }

        private void UpdateHistoryPreview(List<OilHistoryPoint> history, List<CpcOilItem> latest)
        {
            if (latest.Count > 0)
            {
                history.Insert(0, new OilHistoryPoint
                {
                    DateString = latest.FirstOrDefault(x => !string.IsNullOrEmpty(x.EffectiveDate))?.EffectiveDate ?? DateTime.Now.ToString("yyyy/MM/dd"),
                    Price92 = _currentPrices["92"],
                    Price95 = _currentPrices["95"],
                    Price98 = _currentPrices["98"],
                    PriceDiesel = _currentPrices["Diesel"]
                });
            }

            HistoryPreviewGrid.ItemsSource = null;
            HistoryPreviewGrid.ItemsSource = history;
        }

        private void Calculator_Changed(object sender, RoutedEventArgs e)
        {
            UpdateCalculator();
        }

        private void UpdateCalculator()
        {
            if (TxtLitersDisplay == null || TxtTotalCost == null || CmbFuelType == null || SliderLiters == null)
                return;

            double liters = SliderLiters.Value;
            TxtLitersDisplay.Text = $"{liters:0} 公升";

            if (CmbFuelType.SelectedItem is ComboBoxItem selectedItem && selectedItem.Tag is string key)
            {
                decimal unitPrice = _currentPrices.TryGetValue(key, out decimal p) ? p : 0m;
                decimal total = unitPrice * (decimal)liters;
                TxtTotalCost.Text = $"$ {total:N0}";
            }
        }

        private void TaxFuelType_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdateTaxAnalysis();
        }

        private void UpdateTaxAnalysis()
        {
            if (CmbTaxFuelType == null || TxtTaxBaseCost == null || _latestOilItems.Count == 0)
                return;

            if (CmbTaxFuelType.SelectedItem is ComboBoxItem selected && selected.Tag is string key)
            {
                string keyword = key switch
                {
                    "92" => "92",
                    "95" => "95",
                    "98" => "98",
                    _ => "超級柴油"
                };

                var item = _latestOilItems.FirstOrDefault(x => x.ProductName.Contains(keyword));
                if (item == null || item.Price <= 0) return;

                decimal total = item.Price;
                decimal vat = item.VatTax;
                decimal excise = item.ExciseTax;
                decimal baseCost = Math.Max(0, total - vat - excise);

                TxtTaxSummaryTitle.Text = $"每公升 {item.ProductName} 價格組成";
                TxtTaxTotalPrice.Text = $"牌價：{total:0.0} 元/L";

                TxtTaxBaseCost.Text = $"{baseCost:0.00} 元";
                TxtTaxBasePct.Text = $"佔比 {(baseCost / total * 100):0.0}%";

                TxtTaxExcise.Text = $"{excise:0.00} 元";
                TxtTaxExcisePct.Text = $"佔比 {(excise / total * 100):0.0}%";

                TxtTaxVat.Text = $"{vat:0.00} 元";
                TxtTaxVatPct.Text = $"佔比 {(vat / total * 100):0.0}%";

                ColBarCost.Width = new GridLength((double)Math.Max(0.1m, baseCost), GridUnitType.Star);
                ColBarExcise.Width = new GridLength((double)Math.Max(0.1m, excise), GridUnitType.Star);
                ColBarVat.Width = new GridLength((double)Math.Max(0.1m, vat), GridUnitType.Star);
            }
        }
    }

    public class CpcOilItem
    {
        public string ProductName { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public decimal VatTax { get; set; }
        public decimal ExciseTax { get; set; }
        public string EffectiveDate { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
    }

    public class OilHistoryPoint
    {
        public string DateString { get; set; } = string.Empty;
        public decimal Price92 { get; set; }
        public decimal Price95 { get; set; }
        public decimal Price98 { get; set; }
        public decimal PriceDiesel { get; set; }
    }
}