// Adds or removes this plugin's hook entries in a hooks file, keeping every other hook.
// osascript -l JavaScript merge-hooks.js install|remove <target json> <our hooks.json>
ObjC.import('Foundation');
function read(path) {
	const s = $.NSString.stringWithContentsOfFileEncodingError(path, $.NSUTF8StringEncoding, null);
	return s.isNil() ? null : s.js;
}
function run(argv) {
	const [mode, targetArg, oursPath] = argv;
	const target = $(targetArg).stringByResolvingSymlinksInPath.js;
	const oursText = read(oursPath);
	if (oursText === null) return `${oursPath} not found: start the plugin in Macro Deck once, then run this again.`;
	const ours = JSON.parse(oursText).hooks;
	const script = Object.values(ours)[0][0].hooks[0].command;

	const text = read(target);
	let config;
	try { config = text === null || text.trim() === '' ? {} : JSON.parse(text); }
	catch (e) { return `${target} is not valid JSON, so it was left alone: ${e.message}`; }
	const hooks = config.hooks = config.hooks || {};
	const runsOurs = entry => (entry.hooks || []).some(h => h.command === script);

	const changed = [];
	if (mode === 'install') {
		for (const [event, entries] of Object.entries(ours)) {
			const list = hooks[event] = hooks[event] || [];
			if (list.some(runsOurs)) continue;
			list.push(...entries);
			changed.push(event);
		}
	} else if (mode === 'remove') {
		for (const event of Object.keys(hooks)) {
			const before = hooks[event].length;
			hooks[event] = hooks[event]
				.map(e => runsOurs(e) ? Object.assign({}, e, { hooks: e.hooks.filter(h => h.command !== script) }) : e)
				.filter(e => (e.hooks || []).length > 0);
			if (hooks[event].length !== before) changed.push(event);
			if (hooks[event].length === 0) delete hooks[event];
		}
		if (Object.keys(hooks).length === 0) delete config.hooks;
	} else {
		return 'usage: install | remove';
	}
	if (changed.length === 0) return mode === 'install' ? 'The hooks are already there: nothing changed.' : 'No hooks of this plugin found: nothing changed.';

	const fm = $.NSFileManager.defaultManager;
	const backup = target + '.bak-macrodeck';
	if (text !== null) {
		fm.removeItemAtPathError(backup, null);
		fm.copyItemAtPathToPathError(target, backup, null);
	} else {
		fm.createDirectoryAtPathWithIntermediateDirectoriesAttributesError($(target).stringByDeletingLastPathComponent, true, $(), null);
	}
	const ok = $(JSON.stringify(config, null, 2) + '\n').writeToFileAtomicallyEncodingError(target, true, $.NSUTF8StringEncoding, null);
	if (!ok) return `Could not write ${target}.`;
	return (mode === 'install' ? 'Added hooks for: ' : 'Removed hooks for: ') + changed.join(', ') + '\n'
		+ (text !== null ? `Backup of the previous file: ${backup}` : `Created ${target}.`);
}
