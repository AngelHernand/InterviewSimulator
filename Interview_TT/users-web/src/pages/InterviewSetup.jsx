import { useState, useEffect, useMemo } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import toast from 'react-hot-toast';
import interviewService from '../services/interviewService';
import profileService from '../services/profileService';
import Spinner from '../components/UI/Spinner';
import {
  MessageSquare,
  ArrowRight,
  ArrowLeft,
  Zap,
  BrainCircuit,
  Check,
} from 'lucide-react';

const NIVELES = [
  { value: 'Junior', desc: 'Fundamentos y conceptos basicos' },
  { value: 'Mid',    desc: 'Diseno, patrones y trade-offs' },
  { value: 'Senior', desc: 'Arquitectura y liderazgo tecnico' },
];

// Pasos del wizard
const STEP_AREA = 1;
const STEP_PROFILE = 2;
const STEP_LEVEL = 3;
const STEP_STACK = 4;

export default function InterviewSetup() {
  const { user } = useAuth();
  const navigate = useNavigate();

  const [step, setStep] = useState(STEP_AREA);

  // Datos remotos
  const [areas, setAreas] = useState([]);
  const [profiles, setProfiles] = useState([]);
  const [stack, setStack] = useState(null); // { coreTechnologies, complementaryTechnologies }

  // Selecciones
  const [areaId, setAreaId] = useState(null);
  const [profileId, setProfileId] = useState(null);
  const [level, setLevel] = useState('Junior');
  const [selectedTechIds, setSelectedTechIds] = useState(new Set());

  // Loading flags
  const [loadingAreas, setLoadingAreas] = useState(true);
  const [loadingProfiles, setLoadingProfiles] = useState(false);
  const [loadingStack, setLoadingStack] = useState(false);
  const [starting, setStarting] = useState(false);

  // Paso 1: cargar áreas
  useEffect(() => {
    profileService.getAreas()
      .then((res) => setAreas(res.success ? res.data : []))
      .catch(() => setAreas([]))
      .finally(() => setLoadingAreas(false));
  }, []);

  // Paso 2: al elegir área, cargar perfiles
  useEffect(() => {
    if (areaId == null) return;
    setLoadingProfiles(true);
    profileService.getProfiles({ areaId })
      .then((res) => setProfiles(res.success ? res.data : []))
      .catch(() => setProfiles([]))
      .finally(() => setLoadingProfiles(false));
  }, [areaId]);

  // Paso 4: al tener perfil + nivel, cargar stack
  useEffect(() => {
    if (profileId == null || step !== STEP_STACK) return;
    setLoadingStack(true);
    profileService.getProfileStack(profileId, level)
      .then((res) => {
        const data = res.success ? res.data : null;
        setStack(data);
        // Sin pre-selección — el usuario elige explícitamente las tecnologías.
        setSelectedTechIds(new Set());
      })
      .catch(() => setStack(null))
      .finally(() => setLoadingStack(false));
  }, [profileId, level, step]);

  const selectedArea = useMemo(
    () => areas.find((a) => a.id === areaId) ?? null,
    [areas, areaId]
  );
  const selectedProfile = useMemo(
    () => profiles.find((p) => p.id === profileId) ?? null,
    [profiles, profileId]
  );

  // Filtrar perfiles por los que ofrecen el nivel seleccionado (para paso 3)
  const profilesForLevel = useMemo(
    () => profiles.filter((p) => (p.levels ?? []).includes(level)),
    [profiles, level]
  );

  const toggleTech = (techId) => {
    setSelectedTechIds((prev) => {
      const next = new Set(prev);
      if (next.has(techId)) next.delete(techId);
      else next.add(techId);
      return next;
    });
  };

  const handleStart = async () => {
    if (!selectedProfile || selectedTechIds.size === 0) {
      toast.error('Selecciona al menos una tecnología.');
      return;
    }

    setStarting(true);
    try {
      const result = await interviewService.configureInterview({
        profileId: selectedProfile.id,
        level,
        selectedTechnologyIds: Array.from(selectedTechIds),
        tipoEntrevista: 'mixta',
        duracionMinutos: 120,
      });

      if (result.success) {
        toast.success('Entrevista iniciada');
        navigate(`/interview/${result.data.id}`);
      } else {
        toast.error(result.message || 'Error al iniciar la entrevista');
      }
    } catch {
      toast.error('Error al conectar con el servidor');
    } finally {
      setStarting(false);
    }
  };

  // ── Render por paso ────────────────────────────────

  return (
    <div className="max-w-3xl mx-auto space-y-5">
      {/* Hero */}
      <div className="gradient-hero rounded-xl p-6 relative overflow-hidden">
        <div className="absolute -top-10 -right-10 w-36 h-36 rounded-full bg-white/5" />
        <div className="absolute -bottom-6 -left-6 w-24 h-24 rounded-full bg-white/5" />
        <div className="relative z-10 flex items-center gap-4">
          <div className="flex items-center justify-center w-12 h-12 rounded-xl bg-white/10 backdrop-blur">
            <BrainCircuit size={24} className="text-white" />
          </div>
          <div>
            <h1 className="text-lg font-bold text-white">Entrevista simulada con IA</h1>
            <p className="text-primary-200 text-sm">
              Hola, {user?.nombre}. {stepSubtitle(step)}
            </p>
          </div>
        </div>
      </div>

      {/* Progreso */}
      <StepIndicator step={step} />

      {/* Breadcrumb de selecciones */}
      {step > STEP_AREA && (
        <div className="text-xs text-neutral-500 flex flex-wrap gap-2">
          {selectedArea && (
            <span className="px-2 py-1 rounded bg-neutral-100">
              Área: <strong>{selectedArea.name}</strong>
            </span>
          )}
          {selectedProfile && (
            <span className="px-2 py-1 rounded bg-neutral-100">
              Perfil: <strong>{selectedProfile.icon} {selectedProfile.name}</strong>
            </span>
          )}
          {step >= STEP_STACK && (
            <span className="px-2 py-1 rounded bg-neutral-100">
              Nivel: <strong>{level}</strong>
            </span>
          )}
        </div>
      )}

      <div className="card space-y-5">
        {step === STEP_AREA && (
          <StepAreas
            areas={areas}
            loading={loadingAreas}
            onPick={(id) => { setAreaId(id); setStep(STEP_PROFILE); }}
          />
        )}

        {step === STEP_PROFILE && (
          <StepProfiles
            profiles={profiles}
            loading={loadingProfiles}
            onBack={() => setStep(STEP_AREA)}
            onPick={(id) => { setProfileId(id); setStep(STEP_LEVEL); }}
          />
        )}

        {step === STEP_LEVEL && (
          <StepLevel
            profile={selectedProfile}
            level={level}
            onChange={setLevel}
            onBack={() => setStep(STEP_PROFILE)}
            onNext={() => setStep(STEP_STACK)}
          />
        )}

        {step === STEP_STACK && (
          <StepStack
            profile={selectedProfile}
            level={level}
            stack={stack}
            loading={loadingStack}
            selectedTechIds={selectedTechIds}
            onToggle={toggleTech}
            onBack={() => setStep(STEP_LEVEL)}
            onStart={handleStart}
            starting={starting}
          />
        )}
      </div>
    </div>
  );
}

// ── Helpers de render ─────────────────────────────────

function stepSubtitle(step) {
  switch (step) {
    case STEP_AREA:    return 'Elige un área de TI.';
    case STEP_PROFILE: return 'Elige un perfil profesional.';
    case STEP_LEVEL:   return 'Elige el nivel de experiencia.';
    case STEP_STACK:   return 'Revisa el stack y confirma tu selección.';
    default:           return '';
  }
}

function StepIndicator({ step }) {
  const items = [
    { id: STEP_AREA,    label: 'Área' },
    { id: STEP_PROFILE, label: 'Perfil' },
    { id: STEP_LEVEL,   label: 'Nivel' },
    { id: STEP_STACK,   label: 'Stack' },
  ];
  return (
    <div className="flex items-center gap-2">
      {items.map((it, idx) => (
        <div key={it.id} className="flex items-center gap-2 flex-1">
          <div className={`w-7 h-7 rounded-full flex items-center justify-center text-[11px] font-bold ${
            step >= it.id ? 'bg-primary-600 text-white' : 'bg-neutral-200 text-neutral-500'
          }`}>
            {step > it.id ? <Check size={14} /> : it.id}
          </div>
          <span className={`text-xs ${step >= it.id ? 'text-neutral-900 font-semibold' : 'text-neutral-400'}`}>
            {it.label}
          </span>
          {idx < items.length - 1 && (
            <div className={`flex-1 h-px ${step > it.id ? 'bg-primary-600' : 'bg-neutral-200'}`} />
          )}
        </div>
      ))}
    </div>
  );
}

function StepAreas({ areas, loading, onPick }) {
  if (loading) {
    return (
      <div className="flex items-center gap-2 text-sm text-neutral-500">
        <Spinner size="sm" /> Cargando áreas...
      </div>
    );
  }
  if (areas.length === 0) {
    return <p className="text-sm text-neutral-500">No hay áreas disponibles aún.</p>;
  }
  return (
    <div>
      <p className="text-sm font-semibold text-neutral-900 mb-3">Áreas de TI</p>
      <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
        {areas.map((a) => (
          <button
            key={a.id}
            onClick={() => onPick(a.id)}
            className="flex items-center justify-between p-3 rounded-lg border-2 border-neutral-200 hover:border-primary-400 hover:bg-primary-50/40 transition-all text-left"
          >
            <div className="flex items-center gap-3">
              <span
                className="inline-block w-3 h-3 rounded-full"
                style={{ backgroundColor: a.colorHex }}
              />
              <span className="text-sm font-semibold text-neutral-800">{a.name}</span>
            </div>
            <span className="text-[11px] text-neutral-500">{a.profileCount} perfiles</span>
          </button>
        ))}
      </div>
    </div>
  );
}

function StepProfiles({ profiles, loading, onBack, onPick }) {
  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <p className="text-sm font-semibold text-neutral-900">Perfiles profesionales</p>
        <button onClick={onBack} className="text-xs text-neutral-500 hover:text-neutral-800 flex items-center gap-1">
          <ArrowLeft size={14} /> Volver
        </button>
      </div>
      {loading ? (
        <div className="flex items-center gap-2 text-sm text-neutral-500">
          <Spinner size="sm" /> Cargando perfiles...
        </div>
      ) : profiles.length === 0 ? (
        <p className="text-sm text-neutral-500">No hay perfiles en esta área.</p>
      ) : (
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-2">
          {profiles.map((p) => (
            <button
              key={p.id}
              onClick={() => onPick(p.id)}
              className="p-3 rounded-lg border-2 border-neutral-200 hover:border-primary-400 hover:bg-primary-50/40 transition-all text-left"
            >
              <div className="flex items-center gap-2 mb-1">
                <span className="text-xl">{p.icon}</span>
                <span className="text-sm font-semibold text-neutral-900">{p.name}</span>
              </div>
              <p className="text-[11px] text-neutral-500 line-clamp-2">{p.description}</p>
              <div className="flex items-center gap-2 mt-2">
                {(p.levels ?? []).map((lv) => (
                  <span key={lv} className="text-[10px] px-1.5 py-0.5 rounded bg-neutral-100 text-neutral-600">
                    {lv}
                  </span>
                ))}
                <span className="text-[10px] text-neutral-400 ml-auto">{p.technologyCount} techs</span>
              </div>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

function StepLevel({ profile, level, onChange, onBack, onNext }) {
  const available = new Set(profile?.levels ?? ['Junior', 'Mid', 'Senior']);
  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <p className="text-sm font-semibold text-neutral-900">Nivel de experiencia</p>
        <button onClick={onBack} className="text-xs text-neutral-500 hover:text-neutral-800 flex items-center gap-1">
          <ArrowLeft size={14} /> Volver
        </button>
      </div>
      <div className="space-y-2">
        {NIVELES.map((n) => {
          const disabled = !available.has(n.value);
          return (
            <button
              key={n.value}
              disabled={disabled}
              onClick={() => onChange(n.value)}
              className={`w-full flex items-center gap-3 p-3 rounded-lg border-2 text-left transition-all ${
                level === n.value
                  ? 'border-primary-500 bg-primary-50'
                  : disabled
                    ? 'border-neutral-100 bg-neutral-50 opacity-50 cursor-not-allowed'
                    : 'border-neutral-200 hover:border-neutral-300'
              }`}
            >
              <Zap size={16} className={level === n.value ? 'text-primary-600' : 'text-neutral-400'} />
              <div className="flex-1">
                <p className={`text-sm font-semibold ${level === n.value ? 'text-primary-700' : 'text-neutral-700'}`}>
                  {n.value}
                </p>
                <p className="text-[11px] text-neutral-500">{n.desc}</p>
              </div>
              {disabled && (
                <span className="text-[10px] text-neutral-400">No disponible para este perfil</span>
              )}
            </button>
          );
        })}
      </div>
      <button
        onClick={onNext}
        disabled={!available.has(level)}
        className="btn btn-primary w-full"
      >
        Ver stack <ArrowRight size={16} />
      </button>
    </div>
  );
}

function StepStack({ profile, level, stack, loading, selectedTechIds, onToggle, onBack, onStart, starting }) {
  if (loading || !stack) {
    return (
      <div className="flex items-center gap-2 text-sm text-neutral-500">
        <Spinner size="sm" /> Cargando stack del perfil...
      </div>
    );
  }

  const allTechs = [
    ...stack.coreTechnologies,
    ...stack.complementaryTechnologies,
  ];
  const hasUnScraped = allTechs.some((t) => selectedTechIds.has(t.id) && !t.isScraped);
  const selectedCount = selectedTechIds.size;

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <p className="text-sm font-semibold text-neutral-900">
          Stack de {profile?.name} — {level}
        </p>
        <button onClick={onBack} className="text-xs text-neutral-500 hover:text-neutral-800 flex items-center gap-1">
          <ArrowLeft size={14} /> Volver
        </button>
      </div>

      <TechGroup
        title="Tecnologías CORE"
        subtitle="Pilares del perfil. Selecciona sobre cuáles quieres que te entrevisten."
        techs={stack.coreTechnologies}
        selected={selectedTechIds}
        onToggle={onToggle}
        accent="primary"
      />

      <TechGroup
        title="Tecnologías complementarias"
        subtitle="Adicionales para enriquecer la entrevista. Selecciona las que domines o quieras practicar."
        techs={stack.complementaryTechnologies}
        selected={selectedTechIds}
        onToggle={onToggle}
        accent="neutral"
      />

      {hasUnScraped && (
        <div className="p-3 rounded-lg bg-amber-50 border border-amber-200 text-[12px] text-amber-800">
          Algunas de las tecnologías seleccionadas aún no tienen contenido indexado — la entrevista usará el conocimiento base del modelo.
        </div>
      )}

      <button
        onClick={onStart}
        disabled={starting || selectedCount === 0}
        className="btn btn-primary w-full"
      >
        {starting ? (
          <Spinner size="sm" />
        ) : (
          <>
            <MessageSquare size={16} />
            Iniciar entrevista ({selectedCount} {selectedCount === 1 ? 'tecnología' : 'tecnologías'})
            <ArrowRight size={16} />
          </>
        )}
      </button>
    </div>
  );
}

function TechGroup({ title, subtitle, techs, selected, onToggle, accent }) {
  if (techs.length === 0) {
    return (
      <div>
        <p className="text-xs font-semibold text-neutral-800 mb-1">{title}</p>
        <p className="text-[11px] text-neutral-500">Sin tecnologías en este nivel.</p>
      </div>
    );
  }
  return (
    <div>
      <p className="text-xs font-semibold text-neutral-800 mb-1">{title}</p>
      <p className="text-[11px] text-neutral-500 mb-2">{subtitle}</p>
      <div className="flex flex-wrap gap-1.5">
        {techs.map((t) => {
          const isSelected = selected.has(t.id);
          const baseStyle = isSelected
            ? accent === 'primary'
              ? 'border-primary-500 bg-primary-50 text-primary-700'
              : 'border-neutral-600 bg-neutral-100 text-neutral-800'
            : 'border-neutral-200 text-neutral-600 hover:border-neutral-400';
          return (
            <button
              key={t.id}
              onClick={() => onToggle(t.id)}
              className={`px-2.5 py-1 rounded-lg text-xs font-medium border transition-all flex items-center gap-1 ${baseStyle}`}
              title={`${t.category}${t.isScraped ? ' · indexado' : ''}`}
            >
              {isSelected && <Check size={12} />}
              {t.name}
            </button>
          );
        })}
      </div>
    </div>
  );
}
