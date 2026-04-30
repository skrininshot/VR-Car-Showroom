// ProjectInstaller.cs — Zenject Dependency Injection Setup
//
// Single source of truth for the entire object graph. Every service, controller,
// and config is registered here. Swapping an implementation (e.g. the speech
// backend) is a one-line change — no scene edits, no FindObjectOfType calls,
// no static state.
//
// This ScriptableObjectInstaller is assigned to the scene's ProjectContext,
// so bindings are available across all scenes for the app's lifetime.

[CreateAssetMenu(menuName = "VR Showroom/Installers/Project Installer")]
public class ProjectInstaller : ScriptableObjectInstaller<ProjectInstaller>
{
    [Header("AI Configs")]
    [SerializeField] private AIServiceConfig    _aiServiceConfig;
    [SerializeField] private SpeechServiceConfig _speechServiceConfig;
    [SerializeField] private ChatViewConfig      _chatViewConfig;

    [Header("Car Configs")]
    [SerializeField] private PartnerConfig       _partnerConfig;

    public override void InstallBindings()
    {
        // ScriptableObject configs — assigned in the Inspector, injected anywhere.
        Container.BindInstance(_aiServiceConfig).AsSingle();
        Container.BindInstance(_speechServiceConfig).AsSingle();
        Container.BindInstance(_chatViewConfig).AsSingle();
        Container.BindInstance(_partnerConfig).AsSingle();

        // Services registered behind interfaces — swappable and mockable in tests.
        Container.Bind<IAIService>().To<AIService>().AsSingle();
        Container.Bind<ISpeechRecognitionService>().To<SpeechRecognitionService>().AsSingle();
        Container.Bind<ICarPaintService>().To<CarPaintService>().AsSingle();

        // Controllers opt into Zenject's IInitializable / IDisposable lifecycle.
        Container.BindInterfacesAndSelfTo<AIChatController>().AsSingle();
        Container.BindInterfacesAndSelfTo<CarController>().AsSingle();
    }
}
