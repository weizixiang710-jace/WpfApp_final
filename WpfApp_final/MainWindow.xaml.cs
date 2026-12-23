using Microsoft.Win32;
using OxyPlot;
using OxyPlot.Series;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;

namespace WpfApp_final
{
    public partial class MainWindow : Window
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        private const string CpcLatestXmlUrl = "https://vipmbr.cpc.com.tw/CPCSTN/ListPriceWebService.asmx/getCPCMainProdListPrice_XML";
        private const string CpcStationXmlUrl = "https://vipmbr.cpc.com.tw/CPCSTN/STNWebService.asmx/getStationInfo_XML";

        private List<CpcOilItem> _latestOilItems = new();
        private List<CpcStationItem> _allStations = new();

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

                var buttons = new[] { BtnNavDashboard, BtnNavCalculator, BtnNavTax, BtnNavStations };
                foreach (var b in buttons)
                {
                    b.Background = Brushes.Transparent;
                    b.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
                }
                btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B"));
                btn.Foreground = Brushes.White;
            }
        }

        private void OilCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border card && card.Tag is string fuelKey)
            {
                _selectedFuelKey = fuelKey;

                Card92.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
                Card95.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
                Card98.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
                CardDiesel.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));

                string colorHex = fuelKey switch
                {
                    "92" => "#0EA5E9",
                    "95" => "#EAB308",
                    "98" => "#F43F5E",
                    _ => "#10B981"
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
                var stationTask = FetchStationsXmlAsync();

                await Task.WhenAll(latestTask, historyTask, stationTask);

                var latestList = latestTask.Result;
                var historyList = historyTask.Result;
                _allStations = stationTask.Result;

                _latestOilItems = latestList;

                UpdatePriceCards(latestList);
                UpdateHistoryPreview(historyList, latestList);
                UpdateCalculator();
                UpdateTaxAnalysis();
                PopulateCityFilter();
                ApplyStationFilter();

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

            foreach (var table in doc.Descendants().Where(e => e.Name.LocalName == "Table"))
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

        private async Task<List<CpcStationItem>> FetchStationsXmlAsync()
        {
            try
            {
                string xmlString = await _httpClient.GetStringAsync(CpcStationXmlUrl);
                XDocument doc = XDocument.Parse(xmlString);
                var result = new List<CpcStationItem>();

                foreach (var table in doc.Descendants().Where(e => e.Name.LocalName == "Table"))
                {
                    string name = table.Elements().FirstOrDefault(e => e.Name.LocalName == "站名")?.Value?.Trim() ?? string.Empty;
                    if (string.IsNullOrEmpty(name)) continue;

                    string self = table.Elements().FirstOrDefault(e => e.Name.LocalName == "刷卡自助")?.Value?.Trim() ?? string.Empty;

                    result.Add(new CpcStationItem
                    {
                        StationCode = table.Elements().FirstOrDefault(e => e.Name.LocalName == "站代號")?.Value?.Trim() ?? string.Empty,
                        StationName = name,
                        City = table.Elements().FirstOrDefault(e => e.Name.LocalName == "縣市")?.Value?.Trim() ?? string.Empty,
                        District = table.Elements().FirstOrDefault(e => e.Name.LocalName == "鄉鎮區")?.Value?.Trim() ?? string.Empty,
                        Address = table.Elements().FirstOrDefault(e => e.Name.LocalName == "地址")?.Value?.Trim() ?? string.Empty,
                        Phone = table.Elements().FirstOrDefault(e => e.Name.LocalName == "電話")?.Value?.Trim() ?? string.Empty,
                        IsSelfService = self == "1" || self.Equals("Y", StringComparison.OrdinalIgnoreCase) || self == "有"
                    });
                }
                return result;
            }
            catch
            {
                return new List<CpcStationItem>();
            }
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

                // 更新 OxyPlot 圓餅圖
                if (TaxPiePlot != null)
                {
                    var model = new PlotModel
                    {
                        Background = OxyColors.Transparent,
                        TextColor = OxyColor.FromRgb(248, 250, 252)
                    };

                    var pie = new PieSeries
                    {
                        StrokeThickness = 2.0,
                        Stroke = OxyColor.FromRgb(30, 41, 59),
                        InsideLabelPosition = 0.65,
                        AngleSpan = 360,
                        StartAngle = 0,
                        TextColor = OxyColor.FromRgb(248, 250, 252)
                    };

                    pie.Slices.Add(new PieSlice("油品成本", (double)Math.Max(0.01m, baseCost)) { Fill = OxyColor.FromRgb(14, 165, 233) });
                    pie.Slices.Add(new PieSlice("貨物稅", (double)Math.Max(0.01m, excise)) { Fill = OxyColor.FromRgb(245, 158, 11) });
                    pie.Slices.Add(new PieSlice("營業稅", (double)Math.Max(0.01m, vat)) { Fill = OxyColor.FromRgb(244, 63, 94) });

                    model.Series.Add(pie);
                    TaxPiePlot.Model = model;
                }
            }
        }

        // ================= 加油站查詢與匯出 CSV =================
        private void PopulateCityFilter()
        {
            if (CmbCity == null) return;
            var cities = new List<string> { "全部縣市" };
            cities.AddRange(_allStations.Select(s => s.City).Where(c => !string.IsNullOrEmpty(c)).Distinct().OrderBy(c => c));

            CmbCity.ItemsSource = cities;
            CmbCity.SelectedIndex = 0;
        }

        private void CityFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (CmbCity == null || CmbDistrict == null) return;

            string city = CmbCity.SelectedItem?.ToString() ?? "全部縣市";
            var districts = new List<string> { "全部區域" };

            if (city != "全部縣市")
            {
                districts.AddRange(_allStations
                    .Where(s => s.City == city && !string.IsNullOrEmpty(s.District))
                    .Select(s => s.District)
                    .Distinct()
                    .OrderBy(d => d));
            }

            CmbDistrict.ItemsSource = districts;
            CmbDistrict.SelectedIndex = 0;
            ApplyStationFilter();
        }

        private void StationFilter_Changed(object sender, RoutedEventArgs e)
        {
            ApplyStationFilter();
        }

        private void ApplyStationFilter()
        {
            if (StationDataGrid == null || _allStations == null) return;

            string city = CmbCity?.SelectedItem?.ToString() ?? "全部縣市";
            string district = CmbDistrict?.SelectedItem?.ToString() ?? "全部區域";
            string keyword = TxtStationSearch?.Text?.Trim() ?? string.Empty;
            bool onlySelf = ChkSelfService?.IsChecked == true;

            IEnumerable<CpcStationItem> query = _allStations;

            if (city != "全部縣市") query = query.Where(s => s.City == city);
            if (district != "全部區域") query = query.Where(s => s.District == district);
            if (!string.IsNullOrEmpty(keyword))
                query = query.Where(s => s.StationName.Contains(keyword) || s.Address.Contains(keyword));
            if (onlySelf) query = query.Where(s => s.IsSelfService);

            var list = query.ToList();
            StationDataGrid.ItemsSource = list;

            if (TxtStationCount != null)
                TxtStationCount.Text = $"共 {list.Count} 站（總計 {_allStations.Count} 站）";
        }

        private void BtnExportSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = _allStations.Where(s => s.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("請先在清單左側勾選至少一間加油站，再進行匯出！", "提醒", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "匯出所選加油站清單",
                Filter = "CSV 檔案 (*.csv)|*.csv",
                FileName = $"中油加油站清單_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };

            if (dialog.ShowDialog() == true)
            {
                var sb = new StringBuilder();
                sb.AppendLine("站代號,站名,縣市,鄉鎮區,地址,電話,刷卡自助");

                foreach (var s in selected)
                {
                    sb.AppendLine($"{s.StationCode},\"{s.StationName}\",\"{s.City}\",\"{s.District}\",\"{s.Address}\",\"{s.Phone}\",{s.SelfServiceText}");
                }

                // 使用 UTF-8 BOM 確保 Excel 開啟中文不亂碼
                File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
                MessageBox.Show($"成功匯出 {selected.Count} 筆加油站資料！\n路徑：{dialog.FileName}", "匯出完成", MessageBoxButton.OK, MessageBoxImage.Information);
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

    public class CpcStationItem
    {
        public bool IsSelected { get; set; }
        public string StationCode { get; set; } = string.Empty;
        public string StationName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string District { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public bool IsSelfService { get; set; }
        public string SelfServiceText => IsSelfService ? "有" : "無";
    }
}