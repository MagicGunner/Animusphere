function capture_orig_env(isolated_root, env_json_path)
%CAPTURE_ORIG_ENV Record sanitized search path, which -all, MATLAB version,
% toolboxes, and thread settings immediately after running batchcufsm5.m.

    info = struct();
    info.matlabVersion = version;
    info.matlabRelease = version('-release');
    info.architecture = computer('arch');
    info.maxNumCompThreads = maxNumCompThreads;
    info.rngState = rng;

    % Toolboxes (names and versions only; never license numbers)
    v = ver;
    tb = cell(numel(v), 1);
    for k = 1:numel(v)
        tb{k} = struct('name', v(k).Name, 'version', v(k).Version, 'release', v(k).Release);
    end
    info.toolboxes = tb;

    % Sanitized active CUFSM search paths (only entries inside isolated_root)
    iso_norm = strrep(char(isolated_root), '\', '/');
    if endsWith(iso_norm, '/')
        iso_norm = iso_norm(1:end-1);
    end
    raw_paths = strsplit(path, pathsep);
    cufsm_paths = {};
    for k = 1:numel(raw_paths)
        p = strrep(raw_paths{k}, '\', '/');
        if startsWith(lower(p), lower(iso_norm))
            rel = p(length(iso_norm)+1:end);
            if isempty(rel)
                rel = '/';
            end
            cufsm_paths{end+1, 1} = ['<ISOLATED_CUFSM_ROOT>' rel]; %#ok<AGROW>
        end
    end
    info.cufsmSearchPathOrder = cufsm_paths;
    info.totalSearchPathEntries = numel(raw_paths);

    % which -all for every audited function in the FSM call chain & duplicate groups
    audited = { ...
        'batchcufsm5', 'doubler', 'cutwp_prop2', 'yieldMP', 'stresgen', ...
        'base_properties', 'stripmain', 'msort', 'constr_BCFlag', 'elemprop', ...
        'BC_I1_5', 'klocal', 'kglocal', 'trans', 'assemble', 'shapef', ...
        'dispshap', 'dispshp2', 'MxxtoM11', 'stress_to_action' ...
    };
    which_map = struct();
    for k = 1:numel(audited)
        fname = audited{k};
        hits = which('-all', fname);
        if ischar(hits)
            hits = {hits};
        end
        sanitized_hits = cell(numel(hits), 1);
        rel_hits = cell(numel(hits), 1);
        for h = 1:numel(hits)
            hp = strrep(hits{h}, '\', '/');
            if startsWith(lower(hp), lower(iso_norm))
                rel = hp(length(iso_norm)+2:end);
                sanitized_hits{h} = ['<ISOLATED_CUFSM_ROOT>/' rel];
                rel_hits{h} = rel;
            else
                sanitized_hits{h} = '<MATLAB_OR_EXTERNAL>';
                rel_hits{h} = '';
            end
        end
        if isempty(sanitized_hits)
            active_str = '';
            active_rel = '';
        else
            active_str = sanitized_hits{1};
            active_rel = rel_hits{1};
        end
        which_map.(fname) = struct( ...
            'active', active_str, ...
            'activeRelative', active_rel, ...
            'allMatches', {sanitized_hits}, ...
            'allRelative', {rel_hits}, ...
            'shadowedCount', max(0, numel(hits) - 1) ...
        );
    end
    info.whichAll = which_map;

    txt = jsonencode(info, 'PrettyPrint', true);
    fid = fopen(env_json_path, 'w', 'n', 'UTF-8');
    if fid < 0
        error('Cannot open %s for writing.', env_json_path);
    end
    fwrite(fid, txt, 'char');
    fclose(fid);
end
