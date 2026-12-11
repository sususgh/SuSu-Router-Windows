(() => {
  'use strict';
  const root = document.getElementById('plugin-marketplace');
  if (!root) return;
  const tabs = Array.from(root.querySelectorAll('[data-plugin-category]'));
  const list = root.querySelector('[data-plugin-list]');
  const status = root.querySelector('[data-plugin-status]');
  let catalog = null;
  let activeCategory = 'official';

  function render() {
    if (!catalog || !list) return;
    const category = catalog.categories.find(item => item.id === activeCategory);
    const entries = catalog.plugins.filter(item => item.category === activeCategory);
    root.querySelector('[data-plugin-description]').textContent = category ? category.description : '';
    list.replaceChildren();
    if (!entries.length) {
      const empty = document.createElement('div');
      empty.className = 'plugin-empty';
      empty.textContent = activeCategory === 'community'
        ? '目前没有经过项目审核并收录的社区插件。收录前会核验来源、发布者、签名、许可证和兼容性。'
        : activeCategory === 'experimental'
          ? '目前没有已登记的实验插件。实验插件不会自动进入稳定安装源。'
          : '此分类暂时没有插件。';
      list.appendChild(empty);
      return;
    }
    for (const plugin of entries) {
      const card = document.createElement('article');
      card.className = 'plugin-card';
      const head = document.createElement('div');
      head.className = 'plugin-card-head';
      const title = document.createElement('h3');
      title.textContent = plugin.name;
      const version = document.createElement('span');
      version.className = 'plugin-version';
      version.textContent = '版本 ' + plugin.version;
      head.append(title, version);
      const summary = document.createElement('p');
      summary.textContent = plugin.summary;
      const meta = document.createElement('small');
      meta.textContent = '软件包：' + plugin.package + ' · ' +
        (plugin.status === 'source' ? '源码已收录，安装状态需在设备端确认' : '目录登记');
      const docs = document.createElement('a');
      docs.href = plugin.docs;
      docs.textContent = '查看文档';
      docs.rel = 'noopener';
      card.append(head, summary, meta, docs);
      list.appendChild(card);
    }
  }

  tabs.forEach(tab => tab.addEventListener('click', () => {
    activeCategory = tab.dataset.pluginCategory;
    tabs.forEach(item => {
      const selected = item === tab;
      item.classList.toggle('active', selected);
      item.setAttribute('aria-pressed', selected ? 'true' : 'false');
    });
    render();
  }));

  fetch('/susu/plugin-catalog.json', {cache:'no-store', credentials:'same-origin'})
    .then(response => {
      if (!response.ok) throw new Error('HTTP ' + response.status);
      return response.json();
    })
    .then(data => {
      if (!data || data.schema_version !== 1 || !Array.isArray(data.categories) ||
          !Array.isArray(data.plugins)) throw new Error('目录格式不受支持');
      const ids = new Set(data.categories.map(item => item.id));
      if (!['official','community','experimental'].every(id => ids.has(id)) ||
          data.plugins.some(item => !ids.has(item.category) || !item.id || !item.name ||
            !item.package || !item.version || !item.summary || !item.docs)) {
        throw new Error('目录字段校验失败');
      }
      catalog = data;
      status.textContent = '插件目录已加载 · ' + data.plugins.length + ' 个已登记插件';
      render();
    })
    .catch(error => {
      status.textContent = '插件目录暂不可用：' + error.message;
      list.textContent = '未能加载可信插件目录。为安全起见，不会显示或安装未验证的软件包。';
    });
})();
