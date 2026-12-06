using System.Net;
using System.Net.Http.Json;

namespace ZooDesk;

public partial class Form1 : Form
{
    // Один HttpClient на всё окно (занятие 15, п. 4.1).
    // Адрес — из launchSettings.json сервиса ZooShopApi (профиль http)!
    private readonly HttpClient _http = new()
    {
        BaseAddress = new Uri("http://localhost:5201/"),
        Timeout = TimeSpan.FromSeconds(10),
    };

    // «Пульт» отмены текущей загрузки (занятие 14, п. 4.4)
    private CancellationTokenSource? _loadCts;

    public Form1()
    {
        InitializeComponent();
        SetBusy(false);
    }

    // ===== Задание 2. Загрузка списка =====

    private async Task<List<Product>> LoadProductsAsync(
        CancellationToken cancellationToken)
    {
        // Имитация медленной сети: 2 секунды, чтобы увидеть индикатор
        // и успеть нажать «Отмена». После задания 5 строку можно удалить.
        await Task.Delay(2000, cancellationToken);

        List<Product>? items =
            await _http.GetFromJsonAsync<List<Product>>(
                "api/products", cancellationToken);
        return items ?? new List<Product>();
    }

    private async void loadButton_Click(object sender, EventArgs e)
    {
        using var cts = new CancellationTokenSource();
        _loadCts = cts;
        SetBusy(true, "Загрузка...");

        try
        {
            List<Product> items = await LoadProductsAsync(cts.Token);
            productsGrid.DataSource = items;
            SetupGridHeaders();
            statusLabel.Text = $"Загружено записей: {items.Count}";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            statusLabel.Text = "Загрузка отменена пользователем";
        }
        catch (TaskCanceledException)
        {
            statusLabel.Text = "Сервер не ответил вовремя";
            ShowWarning("Сервер не ответил за 10 секунд. Попробуйте позже.");
        }
        catch (HttpRequestException ex)
        {
            statusLabel.Text = "Нет связи с сервером";
            ShowWarning("Нет связи с сервером. Проверьте, запущен ли " +
                "сервис." + Environment.NewLine + ex.Message);
        }
        finally
        {
            _loadCts = null;
            SetBusy(false);
        }
    }

    // ===== Задание 5. Отмена =====

    private void cancelButton_Click(object sender, EventArgs e)
    {
        _loadCts?.Cancel();
    }

    // ===== Задание 3. ЭКСПЕРИМЕНТ: так делать НЕЛЬЗЯ! =====

    private void syncLoadButton_Click(object sender, EventArgs e)
    {
        statusLabel.Text = "Синхронная загрузка...";
        List<Product> items =
            LoadProductsAsync(CancellationToken.None).Result;
        productsGrid.DataSource = items;   // сюда выполнение не дойдёт
    }

    // ===== Задание 4. Добавление записи =====

    private async void addButton_Click(object sender, EventArgs e)
    {
        // Защита в окне: не отправляем запрос, если название пустое
        if (string.IsNullOrWhiteSpace(nameTextBox.Text))
        {
            ShowWarning("Укажите название товара.");
            nameTextBox.Focus();
            return;
        }

        var request = new
        {
            Name = nameTextBox.Text.Trim(),
            Category = categoryTextBox.Text.Trim(),
            Price = priceNumeric.Value,
            Stock = (int)stockNumeric.Value,
        };

        bool added = false;
        SetBusy(true, "Сохранение...");

        try
        {
            HttpResponseMessage response =
                await _http.PostAsJsonAsync("api/products", request);

            if (response.IsSuccessStatusCode)
            {
                Product? created =
                    await response.Content.ReadFromJsonAsync<Product>();
                statusLabel.Text = $"Добавлен товар № {created?.Id}";
                nameTextBox.Clear();
                categoryTextBox.Clear();
                added = true;
            }
            else if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                statusLabel.Text = "Данные не прошли проверку";
                ShowWarning(await ReadValidationErrorsAsync(response));
            }
            else if (response.StatusCode == HttpStatusCode.Conflict)
            {
                // Нарушено бизнес-правило сервиса (название должно быть уникальным)
                statusLabel.Text = "Операция не выполнена";
                ShowWarning(await response.Content.ReadAsStringAsync());
            }
            else
            {
                int code = (int)response.StatusCode;
                statusLabel.Text = $"Ошибка сервера: {code}";
                ShowWarning("Сервер не смог сохранить данные. " +
                    "Попробуйте позже.");
            }
        }
        catch (TaskCanceledException)
        {
            statusLabel.Text = "Сервер не ответил вовремя";
            ShowWarning("Сервер не ответил за 10 секунд. Попробуйте позже.");
        }
        catch (HttpRequestException ex)
        {
            statusLabel.Text = "Нет связи с сервером";
            ShowWarning("Нет связи с сервером. Проверьте, запущен ли " +
                "сервис." + Environment.NewLine + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }

        if (added)
            loadButton.PerformClick();   // обновить таблицу
    }

    // ===== Задание 7 (дополнительно). Удаление выбранного товара =====

    private async void deleteButton_Click(object sender, EventArgs e)
    {
        if (productsGrid.CurrentRow?.DataBoundItem is not Product selected)
        {
            ShowWarning("Выберите товар в таблице.");
            return;
        }

        // Контроль пользователя: спрашиваем подтверждение
        DialogResult answer = MessageBox.Show(
            $"Удалить товар «{selected.Name}»?", "Зоомагазин «Карась»",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
            return;

        bool deleted = false;
        SetBusy(true, "Удаление...");

        try
        {
            HttpResponseMessage response =
                await _http.DeleteAsync($"api/products/{selected.Id}");

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                statusLabel.Text = $"Удалён товар № {selected.Id}";
                deleted = true;
            }
            else if (response.StatusCode == HttpStatusCode.NotFound)
            {
                statusLabel.Text = "Товар уже удалён";
                ShowWarning("Такого товара уже нет на сервере.");
                deleted = true;   // список всё равно стоит обновить
            }
            else
            {
                int code = (int)response.StatusCode;
                statusLabel.Text = $"Ошибка сервера: {code}";
                ShowWarning("Сервер не смог удалить товар. " +
                    "Попробуйте позже.");
            }
        }
        catch (TaskCanceledException)
        {
            statusLabel.Text = "Сервер не ответил вовремя";
            ShowWarning("Сервер не ответил за 10 секунд. Попробуйте позже.");
        }
        catch (HttpRequestException ex)
        {
            statusLabel.Text = "Нет связи с сервером";
            ShowWarning("Нет связи с сервером. Проверьте, запущен ли " +
                "сервис." + Environment.NewLine + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }

        if (deleted)
            loadButton.PerformClick();   // обновить таблицу
    }

    // ===== Вспомогательные методы =====

    // Ответ 400 от ASP.NET Core → список ошибок по-русски
    private static async Task<string> ReadValidationErrorsAsync(
        HttpResponseMessage response)
    {
        ValidationProblem? problem =
            await response.Content.ReadFromJsonAsync<ValidationProblem>();

        if (problem?.Errors is null || problem.Errors.Count == 0)
            return "Данные не прошли проверку на сервере.";

        IEnumerable<string> messages =
            problem.Errors.SelectMany(pair => pair.Value);
        return "Исправьте ошибки:" + Environment.NewLine +
            string.Join(Environment.NewLine, messages);
    }

    // Режим «идёт операция»: кнопки недоступны, индикатор виден
    private void SetBusy(bool busy, string status = "")
    {
        loadButton.Enabled = !busy;
        addButton.Enabled = !busy;
        deleteButton.Enabled = !busy;
        cancelButton.Enabled = busy && _loadCts is not null;
        progressBar.Visible = busy;
        if (status.Length > 0)
            statusLabel.Text = status;
    }

    // Русские заголовки столбцов таблицы
    private void SetupGridHeaders()
    {
        SetHeader(nameof(Product.Id), "№");
        SetHeader(nameof(Product.Name), "Название");
        SetHeader(nameof(Product.Category), "Категория");
        SetHeader(nameof(Product.Price), "Цена, руб.");
        SetHeader(nameof(Product.Stock), "Остаток, шт.");
    }

    private void SetHeader(string propertyName, string headerText)
    {
        if (productsGrid.Columns[propertyName] is DataGridViewColumn column)
            column.HeaderText = headerText;
    }

    // Единое окно предупреждения — принцип согласованности
    private static void ShowWarning(string message) =>
        MessageBox.Show(message, "Зоомагазин «Карась»",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
