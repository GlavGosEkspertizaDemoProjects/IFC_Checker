import React, { useState, useEffect, useRef, useCallback } from 'react';
import * as signalR from '@microsoft/signalr';
import * as XLSX from 'xlsx';

interface ValidationIssue {
  id: number;
  ruleName: string;
  severity: 'Error' | 'Warning' | 'Info';
  elementName: string;
  message: string;
  actualValue?: number;
  requiredValue?: number;
  unit?: string;
}

interface ValidationJob {
  id: string;
  fileName: string;
  status: 'Queued' | 'Processing' | 'Completed' | 'Failed';
  progress: number;
  createdAt: string;
  completedAt?: string;
  issues: ValidationIssue[];
  errorMessage?: string;
}

// В dev-режиме используем относительные пути (Vite-прокси -> localhost:8080),
// в production — заданный URL бэкенда
const API_URL = import.meta.env.DEV ? '' : (import.meta.env.VITE_API_URL || 'https://ifc-checker-r5ju.onrender.com');
const WS_URL = import.meta.env.DEV ? '/ws/validation' : (import.meta.env.VITE_WS_URL || 'https://ifc-checker-r5ju.onrender.com/ws/validation');

function App() {
  const [jobs, setJobs] = useState<ValidationJob[]>([]);
  const [uploading, setUploading] = useState(false);
  const [dragging, setDragging] = useState(false);
  const [connectionStatus, setConnectionStatus] = useState<'connecting' | 'connected' | 'disconnected'>('disconnected');
  // Задачи, детали которых ещё загружаются (чтобы не показывать "не найдено" раньше времени)
  const [loadingIssues, setLoadingIssues] = useState<Set<string>>(new Set());
  // Свёрнутые проверки (id задач). Пустой набор = все развёрнуты.
  // При загрузке новых файлов набор сбрасывается, чтобы все оставались развёрнутыми.
  const [collapsedIds, setCollapsedIds] = useState<Set<string>>(new Set());
  // Выбранный парсер: simple (быстрый) или xbim (полный, медленнее на больших файлах)
  const [parserType, setParserType] = useState<'simple' | 'xbim'>('simple');
  const fileInputRef = useRef<HTMLInputElement>(null);
  const connectionRef = useRef<signalR.HubConnection | null>(null);

  // Дозагрузка деталей конкретной задачи (issues) с сервера
  const refreshJobIssues = useCallback(async (jobId: string) => {
    setLoadingIssues(prev => new Set(prev).add(jobId));
    try {
      const response = await fetch(`${API_URL}/api/jobs/${jobId}`);
      if (response.ok) {
        const fullJob = await response.json();
        setJobs(prev => prev.map(job => 
          job.id === jobId 
            ? { ...job, issues: fullJob.issues || [] }
            : job
        ));
      }
    } catch (err) {
      console.warn('Failed to fetch full job data:', err);
    } finally {
      setLoadingIssues(prev => {
        const next = new Set(prev);
        next.delete(jobId);
        return next;
      });
    }
  }, []);

  // Свернуть/развернуть проверку; при разворачивании дозагружаем детали, если их ещё нет
  const toggleExpanded = useCallback((job: ValidationJob) => {
    setCollapsedIds(prev => {
      const next = new Set(prev);
      if (next.has(job.id)) {
        next.delete(job.id); // развернуть
      } else {
        next.add(job.id); // свернуть
        // В списке задач issues могут не приходить — дозагружаем при первом разворачивании
        if (job.status === 'Completed' && (!job.issues || job.issues.length === 0) && !loadingIssues.has(job.id)) {
          refreshJobIssues(job.id);
        }
      }
      return next;
    });
  }, [loadingIssues, refreshJobIssues]);

  // Подключение к SignalR
  useEffect(() => {
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(WS_URL)
      .withAutomaticReconnect()
      .build();

    connection.on('JobUpdated', (update: { jobId: string; status: string; progress: number; message?: string }) => {
      setJobs(prev => prev.map(job => 
        job.id === update.jobId 
          ? { ...job, status: update.status as any, progress: update.progress }
          : job
      ));
    });

    connection.on('JobCompleted', async (result: any) => {
      // Обновляем только статус — issues НЕ берём из события (они приходят пустыми),
      // а сразу дозагружаем с сервера, чтобы избежать мигания "Несоответствий не найдено"
      setJobs(prev => prev.map(job => 
        job.id === result.id 
          ? { ...job, status: 'Completed', progress: 100 }
          : job
      ));
      await refreshJobIssues(result.id);
    });

    connection.start()
      .then(() => {
        setConnectionStatus('connected');
        console.log('SignalR connected');
      })
      .catch(err => {
        console.error('SignalR connection error:', err);
        setConnectionStatus('disconnected');
      });

    connectionRef.current = connection;

    return () => {
      connection.stop();
    };
  }, [refreshJobIssues]);

  // Загрузка списка задач
  const fetchJobs = useCallback(async () => {
    try {
      const response = await fetch(`${API_URL}/api/jobs`);
      if (response.ok) {
        const data = await response.json();
        setJobs(data);
      }
    } catch (error) {
      console.error('Failed to fetch jobs:', error);
    }
  }, []);

  useEffect(() => {
    fetchJobs();
    const interval = setInterval(fetchJobs, 5000); // Polling fallback
    return () => clearInterval(interval);
  }, [fetchJobs]);

  // Обработка загрузки набора файлов (drag&drop или выбор нескольких файлов)
  const handleFilesUpload = async (files: File[]) => {
    // Фильтруем .ifc, остальные пропускаем молча
    const ifcFiles = files.filter(f => f.name.toLowerCase().endsWith('.ifc'));
    if (ifcFiles.length === 0) {
      alert('Пожалуйста, загрузите файлы формата .ifc');
      return;
    }

    // Предупреждение при выборе xBIM для больших файлов
    if (parserType === 'xbim') {
      const largeFiles = ifcFiles.filter(f => f.size > 10 * 1024 * 1024);
      if (largeFiles.length > 0) {
        const confirmed = window.confirm(
          `Файлов больше 10 МБ: ${largeFiles.length}. Парсер xBIM может работать медленно на больших файлах.\n\n` +
          'Продолжить?'
        );
        if (!confirmed) return;
      }
    }

    setUploading(true);
    // При загрузке новых файлов сворачиваем ВСЕ предыдущие проверки
    // (новые job.id ещё не в списке, поэтому не попадут в этот набор)
    setCollapsedIds(prev => {
      const next = new Set(prev);
      // Сворачиваем все задачи, которые уже есть в списке до загрузки новых
      jobs.forEach(job => next.add(job.id));
      return next;
    });
    // Загружаем последовательно, чтобы не перегружать очередь
    for (const file of ifcFiles) {
      const formData = new FormData();
      formData.append('file', file);
      formData.append('parserType', parserType);

      try {
        const response = await fetch(`${API_URL}/api/upload`, {
          method: 'POST',
          body: formData,
        });

        if (response.ok) {
          const result = await response.json();
          // Добавляем новую задачу в список
          setJobs(prev => [{
            id: result.jobId,
            fileName: file.name,
            status: 'Queued',
            progress: 0,
            createdAt: new Date().toISOString(),
            issues: []
          }, ...prev]);

          // Подписываемся на обновления этой задачи (только если соединение установлено)
          if (connectionRef.current && connectionRef.current.state === signalR.HubConnectionState.Connected) {
            try {
              await connectionRef.current.invoke('JoinJobGroup', result.jobId);
            } catch (err) {
              console.warn('Failed to join job group:', err);
            }
          }
        } else {
          const error = await response.json();
          alert(`Ошибка при загрузке файла ${file.name}: ${error.error || 'неизвестная ошибка'}`);
        }
      } catch (error) {
        console.error('Upload error:', error);
        alert(`Ошибка при загрузке файла ${file.name}`);
      }
    }
    setUploading(false);
  };

  const handleDrop = (e: React.DragEvent) => {
    e.preventDefault();
    setDragging(false);
    const files = Array.from(e.dataTransfer.files);
    if (files.length > 0) handleFilesUpload(files);
  };

  const handleDragOver = (e: React.DragEvent) => {
    e.preventDefault();
    setDragging(true);
  };

  const handleDragLeave = () => {
    setDragging(false);
  };

  const handleFileSelect = (e: React.ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(e.target.files || []);
    if (files.length > 0) handleFilesUpload(files);
    // Сбрасываем значение, чтобы повторный выбор того же файла сработал
    e.target.value = '';
  };

  // Скачивание отчёта в Excel по результатам проверки
  const handleDownloadReport = async (job: ValidationJob) => {
    try {
      const response = await fetch(`${API_URL}/api/jobs/${job.id}/report`);
      if (!response.ok) {
        const err = await response.json();
        alert(err.error || 'Не удалось получить отчёт');
        return;
      }
      const report = await response.json();

      // Лист с данными по элементам + суммарная информация внизу
      const rows = report.elements.map((e: any) => ({
        'Элемент': e.elementName,
        'Тип': e.type,
        'Материал': e.material || '—',
        'Толщина, мм': e.thickness ?? '—',
        'Площадь, м²': e.area ?? '—',
        'Результат': e.result,
        'Замечания': e.messages || '—'
      }));

      const ws = XLSX.utils.json_to_sheet(rows);
      // Ширина колонок
      ws['!cols'] = [
        { wch: 40 }, { wch: 10 }, { wch: 25 },
        { wch: 12 }, { wch: 12 }, { wch: 16 }, { wch: 60 }
      ];

      // Суммарная информация под таблицей
      const summaryStart = rows.length + 3;
      const summary: any[] = [
        [],
        ['ИТОГИ ПРОВЕРКИ'],
        ['Всего элементов проверено', report.summary.total],
        ['Успешно прошли проверку', report.summary.passed],
        ['С предупреждениями', report.summary.warnings],
        ['С ошибками', report.summary.errors]
      ];
      XLSX.utils.sheet_add_aoa(ws, summary, { origin: summaryStart });

      const wb = XLSX.utils.book_new();
      XLSX.utils.book_append_sheet(wb, ws, 'Отчёт проверки');

      // Имя файла: исходное имя без расширения + "_report.xlsx"
      const baseName = job.fileName.replace(/\.ifc$/i, '');
      XLSX.writeFile(wb, `${baseName}_report.xlsx`);
    } catch (error) {
      console.error('Report error:', error);
      alert('Ошибка при формировании отчёта');
    }
  };

  const getStatusClass = (status: string) => {
    switch (status) {
      case 'Queued': return 'status-queued';
      case 'Processing': return 'status-processing';
      case 'Completed': return 'status-completed';
      case 'Failed': return 'status-failed';
      default: return '';
    }
  };

  const getSeverityClass = (severity: string) => {
    switch (severity) {
      case 'Error': return 'severity-error';
      case 'Warning': return 'severity-warning';
      case 'Info': return 'severity-info';
      default: return '';
    }
  };

  // Общий результат проверки: ошибки важнее предупреждений
  const getOverallResult = (job: ValidationJob): { color: string; icon: string; label: string } => {
    const issues = job.issues || [];
    if (issues.some(i => i.severity === 'Error')) {
      return { color: '#e74c3c', icon: '✖', label: 'ошибка' };
    }
    if (issues.some(i => i.severity === 'Warning')) {
      return { color: '#f39c12', icon: '⚠', label: 'предупреждение' };
    }
    return { color: '#27ae60', icon: '✓', label: 'успешно' };
  };

  return (
    <div className="container">
      <header>
        <h1>🏗️ IFC Checker</h1>
        <p>Валидация BIM-моделей по правилам СП</p>
        <div style={{ marginTop: 10, fontSize: '0.9rem' }}>
          WebSocket: {connectionStatus === 'connected' ? '🟢 Подключено' : connectionStatus === 'connecting' ? '🟡 Подключение...' : '🔴 Отключено'}
        </div>
      </header>

      <section className="upload-section">
        {/* Выбор парсера */}
        <div style={{ marginBottom: 15, textAlign: 'left' }}>
          <label style={{ display: 'block', marginBottom: 8, fontWeight: 'bold' }}>
            Парсер IFC:
          </label>
          <div style={{ display: 'flex', gap: 15, alignItems: 'center' }}>
            <label style={{ display: 'flex', alignItems: 'center', gap: 5, cursor: 'pointer' }}>
              <input
                type="radio"
                name="parser"
                value="simple"
                checked={parserType === 'simple'}
                onChange={() => setParserType('simple')}
              />
              <span>Быстрый (упрощённый)</span>
            </label>
            <label style={{ display: 'flex', alignItems: 'center', gap: 5, cursor: 'pointer' }}>
              <input
                type="radio"
                name="parser"
                value="xbim"
                checked={parserType === 'xbim'}
                onChange={() => setParserType('xbim')}
              />
              <span>Полный (xBIM)</span>
            </label>
          </div>
          {parserType === 'xbim' && (
            <p style={{ marginTop: 8, fontSize: '0.85rem', color: '#e74c3c' }}>
              ⚠ xBIM полноценно разбирает схему IFC, но может работать медленно на файлах больше 10 МБ.
            </p>
          )}
        </div>

        <div
          className={`upload-area ${dragging ? 'dragging' : ''}`}
          onDrop={handleDrop}
          onDragOver={handleDragOver}
          onDragLeave={handleDragLeave}
          onClick={() => fileInputRef.current?.click()}
        >
          <p style={{ fontSize: '1.2rem', marginBottom: 10 }}>
            📁 Перетащите .ifc файлы сюда или нажмите для выбора
          </p>
          <input
            ref={fileInputRef}
            type="file"
            accept=".ifc"
            multiple
            onChange={handleFileSelect}
            className="file-input"
            disabled={uploading}
          />
          <button 
            className="upload-btn" 
            disabled={uploading}
            onClick={(e) => {
              e.stopPropagation();
              fileInputRef.current?.click();
            }}
          >
            {uploading ? <span className="loading"></span> : 'Выбрать файл'}
          </button>
        </div>
      </section>

      <section className="jobs-section">
        <h2 style={{ marginBottom: 20 }}>История проверок</h2>
        
        {jobs.length === 0 ? (
          <div className="empty-state">
            <p>Пока нет проверок. Загрузите IFC-файл для начала работы.</p>
          </div>
        ) : (
          jobs.map((job, index) => {
            const overall = getOverallResult(job);
            const isCollapsed = collapsedIds.has(job.id);
            // Все проверки развёрнуты по умолчанию; сворачиваются только явно пользователем
            const isCollapsible = index > 0; // последняя всегда развёрнута

            // Свёрнутая строка (только если пользователь явно свернул и это не последняя проверка)
            if (isCollapsible && isCollapsed) {
              return (
                <div
                  key={job.id}
                  onClick={() => toggleExpanded(job)}
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    padding: '10px 15px',
                    marginBottom: 8,
                    background: '#fff',
                    borderRadius: 8,
                    boxShadow: '0 1px 3px rgba(0,0,0,0.1)',
                    fontSize: '0.9rem',
                    cursor: 'pointer'
                  }}
                  title="Нажмите, чтобы развернуть"
                >
                  <span style={{ color: '#2c3e50' }}>
                    <span style={{ color: '#7f8c8d', marginRight: 8 }}>▸</span>
                    {job.fileName}
                  </span>
                  {job.status === 'Completed' ? (
                    <span style={{ color: overall.color, fontWeight: 'bold' }}>
                      {overall.icon} {overall.label}
                    </span>
                  ) : (
                    <span className={`job-status ${getStatusClass(job.status)}`}>
                      {job.status === 'Queued' && 'В очереди'}
                      {job.status === 'Processing' && 'Обработка...'}
                      {job.status === 'Failed' && 'Ошибка'}
                    </span>
                  )}
                </div>
              );
            }

            return (
            <div
              key={job.id}
              className="job-card"
              onClick={isCollapsible ? () => toggleExpanded(job) : undefined}
              style={isCollapsible ? { cursor: 'pointer' } : undefined}
            >
              <div className="job-header">
                <span className="job-filename">
                  {isCollapsible && (
                    <span style={{ color: '#7f8c8d', marginRight: 8 }} title="Нажмите, чтобы свернуть">
                      ▾
                    </span>
                  )}
                  {job.fileName}
                </span>
                <span
                  className={`job-status ${getStatusClass(job.status)}`}
                  style={job.status === 'Completed' ? { color: overall.color, borderColor: overall.color } : undefined}
                >
                  {job.status === 'Queued' && 'В очереди'}
                  {job.status === 'Processing' && 'Обработка...'}
                  {job.status === 'Completed' && 'Завершено'}
                  {job.status === 'Failed' && 'Ошибка'}
                </span>
              </div>
              
              {(job.status === 'Processing' || job.status === 'Queued') && (
                <div className="progress-bar">
                  <div 
                    className="progress-fill" 
                    style={{ width: `${job.progress}%` }}
                  ></div>
                </div>
              )}

              {/* Содержимое карточки: клик внутри не сворачивает проверку */}
              <div onClick={index > 0 ? e => e.stopPropagation() : undefined}>
              {job.status === 'Completed' && job.issues && job.issues.length > 0 && (
                <div>
                  <h3 style={{ margin: '15px 0 10px', fontSize: '1rem' }}>
                    Найдено несоответствий: {job.issues.length}
                  </h3>
                  <table className="issues-table">
                    <thead>
                      <tr>
                        <th>Правило</th>
                        <th>Серьёзность</th>
                        <th>Элемент</th>
                        <th>Сообщение</th>
                        <th>Значение</th>
                      </tr>
                    </thead>
                    <tbody>
                      {job.issues.map(issue => (
                        <tr key={issue.id}>
                          <td>{issue.ruleName}</td>
                          <td className={getSeverityClass(issue.severity)}>
                            {issue.severity}
                          </td>
                          <td>{issue.elementName}</td>
                          <td>{issue.message}</td>
                          <td>
                            {issue.actualValue !== undefined && issue.requiredValue !== undefined ? (
                              `${issue.actualValue} / ≥${issue.requiredValue} ${issue.unit}`
                            ) : issue.actualValue !== undefined ? (
                              `${issue.actualValue} ${issue.unit}`
                            ) : '—'}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}

              {job.status === 'Completed' && (
                <div style={{ marginTop: 10 }}>
                  {loadingIssues.has(job.id) ? (
                    <p style={{ color: '#7f8c8d' }}>
                      <span className="loading"></span> Загрузка результатов...
                    </p>
                  ) : job.issues && job.issues.length > 0 ? (
                    <p style={{ color: overall.color, fontWeight: 'bold' }}>
                      {overall.icon} Найдено несоответствий: {job.issues.length}
                    </p>
                  ) : (
                    <p style={{ color: '#27ae60', fontWeight: 'bold' }}>
                      ✓ Несоответствий не найдено
                    </p>
                  )}
                </div>
              )}

              {job.status === 'Failed' && job.errorMessage && (
                <p style={{ color: '#e74c3c', marginTop: 10 }}>
                  Ошибка: {job.errorMessage}
                </p>
              )}

              {/* Дата проверки и кнопка выгрузки отчёта — в одной строке */}
              {job.status === 'Completed' ? (
                <div style={{ marginTop: 10, display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10 }}>
                  <span style={{ fontSize: '0.85rem', color: '#7f8c8d' }}>
                    Создано: {new Date(job.createdAt).toLocaleString('ru-RU')}
                    {job.completedAt && ` | Завершено: ${new Date(job.completedAt).toLocaleString('ru-RU')}`}
                  </span>
                  <button
                    onClick={() => handleDownloadReport(job)}
                    style={{
                      padding: '6px 14px',
                      background: 'transparent',
                      color: '#2c3e50',
                      border: '2px solid #2c3e50',
                      borderRadius: 6,
                      cursor: 'pointer',
                      fontSize: '0.85rem',
                      fontWeight: 'bold',
                      whiteSpace: 'nowrap'
                    }}
                  >
                    📥 Скачать отчёт (Excel)
                  </button>
                </div>
              ) : (
                <div style={{ marginTop: 10, fontSize: '0.85rem', color: '#7f8c8d' }}>
                  Создано: {new Date(job.createdAt).toLocaleString('ru-RU')}
                  {job.completedAt && ` | Завершено: ${new Date(job.completedAt).toLocaleString('ru-RU')}`}
                </div>
              )}
              </div>
            </div>
            );
          })
        )}
      </section>
    </div>
  );
}

export default App;