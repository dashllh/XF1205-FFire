using CsvHelper;
using System.Globalization;
using OfficeOpenXml;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using MSExcel = Microsoft.Office.Interop.Excel;
using System.Runtime.InteropServices;

namespace XF1205_FFire
{
    /* 直接从传感器采集数据的版本(从SignalR客户端获取传感器数据的版本另做开发) */
    public class TestDataRecorder
    {
        //计时线程
        private readonly System.Threading.Timer _timer;
        // 数据采集计数器
        private int _counter;
        // 传感器原始数据缓存
        private List<SensorData> _sensorDataBuffer;
        // 样品数据模型
        private DataModel? _dataModel;
        // 样品试验视图窗体对象
        private TestForm? _view;
        // 视图显示模型
        private TestViewModel _viewModel;
        // 生成报表时的提示框窗体
        private ProgressForm progress;

        public TestDataRecorder()
        {
            _timer = new(RecordData);
            _counter = 0;
            _sensorDataBuffer = new List<SensorData>();
            _viewModel = new();
            progress = new ProgressForm();
        }

        public void BindView(TestForm view)
        {
            _view = view;
        }

        /* 从全局传感器数据缓存中获取最新传感器数据
           返回值:
                  true - 成功获取传感器最新数据
                  false - 获取最新数据失败
        */
        private bool FetchSensorData()
        {
            var sensorData = AppData.Data?["SensorData"] as SensorData;
            if (sensorData is not null)
            {
                _viewModel.SensorData.OilTemperature = sensorData.OilTemperature;
            }

            return true;
        }
        
        // 试验数据记录线程函数
        private void RecordData(object? status)
        {
            // 获取传感器最新数据,如果获取失败则跳过本轮,
            if (!FetchSensorData())
                return;

            // 保存传感器最新数据
            _sensorDataBuffer.Add(new SensorData
            {
                Timer = _counter,
                OilTemperature = _viewModel.SensorData.OilTemperature
            });

            // 更新样品试验视图界面显示
            _viewModel.Counter = _counter;
            _view?.UpdateDisplay(_viewModel);

            // 增加采集计数器
            _counter++;
        }

        public void Start()
        {
            // 清零数据采集计时器
            _counter = 0;
            // 清空数据采集缓存
            _sensorDataBuffer?.Clear();
            // 设置采集周期为1秒
            _timer.Change(0, 1000);
        }

        public void Stop()
        {
            _timer.Change(0, Timeout.Infinite);                   
        }

        public void OutputTestData()
        {      
            progress.Show();
            progress.Invoke(new Action(() =>
            {
                progress.Update();
            }));

            _dataModel = AppData.Data?["TestData"] as DataModel;
            if (_dataModel == null)
            {
                MessageBox.Show("系统未检测到已录入的样品信息,无法生成报告。", "系统提示", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            /* 创建本地存储目录 */
            string prodpath = $"E:\\灭火毯项目报表部署文件\\XF 1205-2014 FFire\\{_dataModel.SampleId}";
            //string prodpath = $"D:\\XF 1205-2014 FFire\\{_dataModel.SampleId}";
            string smppath = $"{prodpath}\\{_dataModel.TestId}";
            string datapath = $"{smppath}\\data";
            string rptpath = $"{smppath}\\report";

            try
            {
                /* 创建本次试验结果文件的存储目录 */
                //试验样品根目录
                Directory.CreateDirectory(prodpath);
                //本次试验根目录
                Directory.CreateDirectory(smppath);
                //本次试验原始数据目录
                Directory.CreateDirectory(datapath);
                //本次试验报表目录
                Directory.CreateDirectory(rptpath);

                /* 保存本次试验数据文件 */
                // 使用CsvHelper保存传感器采集数据
                using (var writer = new StreamWriter($"{datapath}\\sensordata.csv", false))
                using (var csvwriter = new CsvWriter(writer, CultureInfo.InvariantCulture))
                {
                    //写入数据内容
                    csvwriter.WriteRecords(_sensorDataBuffer);
                }

                // 使用EPPlus加载csv格式传感器数据
                ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                var format = new ExcelTextFormat()
                {
                    Delimiter = ',',
                    EOL = "\r"    // 修改行尾结束符,默认为 "\r\n" ("\r"为回车符 "\n"为换行符);
                                  // 字符类型引用符 format.TextQualifier = '"';
                };

                using (ExcelPackage excelPack = new ExcelPackage(new FileInfo(@"E:\\灭火毯项目报表部署文件\\XF 1205-2014 FFire\\chart_template.xlsx")))
                //using (ExcelPackage excelPack = new ExcelPackage(new FileInfo(@"D:\\XF 1205-2014 FFire\\chart_template.xlsx"))) 
                {
                    // 加载传感器温度原始数据
                    excelPack.Workbook.Worksheets[0].Cells["A1"].LoadFromText(new FileInfo($"{datapath}\\sensordata.csv"), format,
                        OfficeOpenXml.Table.TableStyles.None, true);
                    // 保存至指定文件夹
                    excelPack.SaveAs($"{datapath}\\chart.xlsx");
                }

                // 加载报表文件并保存温度图表为本地文件
                MSExcel.Application oApp;
                MSExcel.Workbook oWorkbook;
                MSExcel.Worksheet oWorksheet;
                oApp = new MSExcel.Application();
                oApp.Visible = false;
                oApp.DisplayAlerts = false;
                oWorkbook = oApp.Workbooks.OpenXML($"{datapath}\\chart.xlsx");
                oWorksheet = oWorkbook.Worksheets.Item[1];

                // 将图表对象复制到系统剪贴板
                oWorksheet.Shapes.Item(1).Copy();
                oWorkbook.Close(false);
                oApp.Quit();

                // 释放COM对象
                Marshal.ReleaseComObject(oWorksheet);
                Marshal.ReleaseComObject(oWorkbook);
                Marshal.ReleaseComObject(oApp);

                // 使用 DevExpress Office API 填写Word格式的试验报表
                using (var wordProcessor = new RichEditDocumentServer())
                {
                    wordProcessor.LoadDocument(@"E:\\灭火毯项目报表部署文件\\XF 1205-2014 FFire\\template.docx");
                    //wordProcessor.LoadDocument(@"D:\\XF 1205-2014 FFire\\template.docx");                    
                    Document document = wordProcessor.Document;
                    // 设置Word格式试验报表的表格数据
                    /* 填充非表格化数据 */
                    // 检验日期
                    document.Replace(document.FindAll("[testdate]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.TestDate.ToString("yyyy年MM月dd日"));
                    // 检验人员
                    document.Replace(document.FindAll("[operator]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Operator);
                    // 设置实验室湿度
                    document.Replace(document.FindAll("[humidity]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Humidity.ToString());
                    // 设置实验室温度
                    document.Replace(document.FindAll("[labtemp]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.LabTemperature.ToString());
                    // 设置报告编号
                    document.Replace(document.FindAll("[rptno]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.ReportId);
                    // 产品名称 
                    document.Replace(document.FindAll("[productname]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.ProductName);
                    // 样品编号
                    document.Replace(document.FindAll("[sampleid]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.SampleId);
                    // 试验编号(标识号)
                    document.Replace(document.FindAll("[testid]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.TestId);
                    // 检验依据
                    document.Replace(document.FindAll("[testaccord]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.TestAccord);
                    //食用油品类
                    document.Replace(document.FindAll("[oiltype]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.OilType);
                    //食用油用量
                    document.Replace(document.FindAll("[oilamount]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.OilAmount);
                    //油面全部起火时间(min)
                    document.Replace(document.FindAll("[oilfullfiretime]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.OilFullFireTime.ToString());
                    //油面全部起火温度(℃)
                    document.Replace(document.FindAll("[oilfullfiretemp]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.OilFullFireTemp.ToString("0.0"));
                    // 样品养护时间
                    document.Replace(document.FindAll("[productpreparetime]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.ProductPrepareTime);
                    // 设备检定日期
                    document.Replace(document.FindAll("[apparatuscheckdate]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.ApparatusCheckDate);
                    // 设备编号
                    document.Replace(document.FindAll("[apparatusid]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.ApparatusId);
                    // 试验结论1
                    document.Replace(document.FindAll("[result1]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Result1 ? "■ 符合 \r□ 不符合" : "□ 符合 \r■ " + _dataModel.NGReason1 + "不符合");
                    // 试验结论2
                    document.Replace(document.FindAll("[result2]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Result2 ? "■ 符合 \r□ 不符合" : "□ 符合 \r■ " + _dataModel.NGReason2 + "不符合");
                    // 试验结论3
                    document.Replace(document.FindAll("[result3]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Result3 ? "■ 符合 \r□ 不符合" : "□ 符合 \r■ " + _dataModel.NGReason3 + "不符合");
                    // 最终试验结论
                    document.Replace(document.FindAll("[finalresult]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.FinalResult ? "■ 符合 \r□ 不符合" : "□ 符合 \r■ " + "不符合: " + _dataModel.NGFinalReason);
                    // 试验地点
                    if (_dataModel.TestAddressOption == "1")
                    {
                        document.Replace(document.FindAll("[option1]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], "☑ ");
                        document.Replace(document.FindAll("[option2]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], "□ ");
                    }                        
                    else if (_dataModel.TestAddressOption == "2")
                    {
                        document.Replace(document.FindAll("[option1]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], "□ ");
                        document.Replace(document.FindAll("[option2]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], "☑ ");
                    }
                    document.Replace(document.FindAll("[address2]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0],_dataModel.OtherTestAddress);
                    // 试验备注
                    //document.Replace(document.FindAll("[memo]", DevExpress.XtraRichEdit.API.Native.SearchOptions.WholeWord)[0], _dataModel.Memo);

                    // 在表格中插入温度曲线图
                    DevExpress.XtraRichEdit.API.Native.Table table = document.Tables[0];
                    table.BeginUpdate();
                    document.Images.Insert(table[11, 0].Range.Start, Clipboard.GetImage());
                    table.EndUpdate();

                    Clipboard.Clear();
                    wordProcessor.SaveDocument($"{rptpath}\\report.docx", DevExpress.XtraRichEdit.DocumentFormat.OpenXml);
                }
                MessageBox.Show("生成报告成功!", "系统提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "系统异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
                
            }
            finally
            {
                progress.Invoke(new Action(() =>
                {
                    progress.Close();
                }));                
            }

            // 重置试验控制变量
            _counter = 0;
            // 清空采集数据缓存
            _sensorDataBuffer?.Clear();
            // 重置试验界面显示
            _view?.ResetDisplay();
        }
    }
}
