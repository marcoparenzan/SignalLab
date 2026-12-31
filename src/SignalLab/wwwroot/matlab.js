// Monaco has no MATLAB language: a small tokenizer for MatSharp scripts.
require(['vs/editor/editor.main'], () => {
    monaco.languages.register({ id: 'matlab' });
    monaco.languages.setLanguageConfiguration('matlab', { comments: { lineComment: '%' }, brackets: [['(', ')'], ['[', ']'], ['{', '}']] });
    monaco.languages.setMonarchTokensProvider('matlab', {
        keywords: ['break', 'case', 'catch', 'continue', 'do', 'else', 'elseif', 'end', 'for', 'function', 'global', 'if', 'otherwise',
            'persistent', 'return', 'switch', 'try', 'until', 'while'],
        tokenizer: {
            root: [
                [/[%#].*$/, 'comment'],
                [/[a-zA-Z_]\w*/, { cases: { '@keywords': 'keyword', '@default': 'identifier' } }],
                [/\d+(\.\d+)?([eE][+-]?\d+)?/, 'number'],
                [/"[^"]*"/, 'string'],
                // A quote after a name or a closing bracket is a transpose, otherwise it opens a string.
                [/(?<=[\w)\]}.])'/, 'operator'],
                [/'[^']*'/, 'string'],
            ],
        },
    });
});
