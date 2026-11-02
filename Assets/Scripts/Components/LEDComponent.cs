using System.Collections.Generic;
using UnityEngine;
using Simulation;

public class LEDComponent : CircuitComponent
{
    [Header("LED Properties")]
    public float forwardVoltage = 2.0f;
    public float maxSafeCurrent = 0.030f;
    float ledResistance;
    public Color ledColor = Color.red;


    [Header("Visuals")]
    public MeshRenderer bulbRender;
    public Material bulbGlowMaterial;
    public Material ledMat;
    public Light glowLight;
    public ParticleSystem[] blownParticles;

    [Header("LED Colors")]
    public Color infraredColor;
    public Color redColor;
    public Color orangeColor;
    public Color yellowColor;
    public Color greenColor;
    public Color blueColor;
    public Color whiteColor;
    public Color ultraVioletColor;

    public Mesh ledTopPartBrokenMesh;
    public Mesh ledBottomBrokenPartMesh;
    public Material blownMaterial;


    private LEDAudioController ledAudioController;


    public enum LEDState {Off, Glowing, Blown};
    public LEDState currentState = LEDState.Off;

    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");


    private void Start()
    {
        currentState = LEDState.Off;
        ledAudioController = GetComponent<LEDAudioController>();

        if (maxSafeCurrent > 0f && forwardVoltage > 0f)
            ledResistance = forwardVoltage / maxSafeCurrent;
        else
            ledResistance = 100f;
    }

    public override bool CanSnap => currentState != LEDState.Blown;

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        if (currentState == LEDState.Blown) return;
        if (!IsFullyConnected()) return;

        float voltageDrop = GetVoltageDrop(0, 1);

        // Non-linear model:
        // If V < Vf, LED is effectively an open circuit (very high resistance)
        // If V >= Vf, LED conducts with its dynamic resistance
        if (voltageDrop < forwardVoltage)
        {
            ledResistance = 1e6f; // 1 Megaohm (effectively open)
        }
        else
        {
            // Use the nominal resistance: R = Vf / Imax
            ledResistance = forwardVoltage / maxSafeCurrent;
        }
    }

    public override void Simulate(CircuitSolver solver)
    {
        if (currentState == LEDState.Blown) return;

        if (!IsFullyConnected())
        {
            SetState(LEDState.Off);
            return;
        }

        float voltageDrop = GetVoltageDrop(0, 1);

        if (voltageDrop < forwardVoltage)
        {
            SetState(LEDState.Off);
            return;
        }

        // Use current based on the resistance we set in UpdateState
        float current = voltageDrop / ledResistance;

        if (current > maxSafeCurrent)
        {
            Debug.Log($"[LED {GetInstanceID()}] Blown due to overcurrent: {current}A");
            SetState(LEDState.Blown);
        }
        else
        {
            SetState(LEDState.Glowing);
        }
    }

    public override void Stamp(double[,] G, double[] I, int groundNodeIndex)
    {
        if (currentState == LEDState.Blown) return;
        if (legs.Length < 2) return;

        Node nodeA = legs[0].node;
        Node nodeB = legs[1].node;
        if (nodeA == null || nodeB == null) return;

        int idxA = nodeA.nodeId;
        int idxB = nodeB.nodeId;

        double g = 1.0 / ledResistance;

        int matrixA = (idxA == groundNodeIndex) ? -1 : (idxA < groundNodeIndex ? idxA : idxA - 1);
        int matrixB = (idxB == groundNodeIndex) ? -1 : (idxB < groundNodeIndex ? idxB : idxB - 1);

        if (matrixA != -1 && matrixB != -1)
        {
            G[matrixA, matrixA] += g;
            G[matrixB, matrixB] += g;
            G[matrixA, matrixB] -= g;
            G[matrixB, matrixA] -= g;
        }
        else if (matrixA == -1 && matrixB != -1)
        {
            G[matrixB, matrixB] += g;
        }
        else if (matrixA != -1 && matrixB == -1)
        {
            G[matrixA, matrixA] += g;
        }
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        // Legacy stamp - no longer used by CircuitEngine
    }

    public override void ResetState()
    {
        if (currentState == LEDState.Blown) return;
        currentState = LEDState.Off;
        ApplyOff();
    }

    public override void SetValue(float value)
    {
        if (bulbRender != null)
            bulbGlowMaterial = bulbRender.material;

        if (ledMat != null)
            ledMat = new Material(ledMat);

        forwardVoltage = value;
        if (forwardVoltage <= 2.2f && forwardVoltage >= 1.8f)
            maxSafeCurrent = 0.030f;
        else if (forwardVoltage >= 3.0f && forwardVoltage <= 3.6f)
            maxSafeCurrent = 0.025f;
        else
            maxSafeCurrent = 0.050f;

        ledResistance = forwardVoltage / maxSafeCurrent;
        AssignColorBasedOnVoltage(forwardVoltage);
    }

    private void AssignColorBasedOnVoltage(float fwdVoltage)
    {
        switch(fwdVoltage)
        {
            case 1.2f:
            AssignColor(infraredColor);
            break;
            case 2f:
            AssignColor(redColor);
            break;
            case 2.0001f:
            AssignColor(orangeColor);
            break;
            case 2.1f:
            AssignColor(yellowColor);
            break;
            case 3f:
            AssignColor(greenColor);
            break;
            case 3.2f:
            AssignColor(blueColor);
            break;
            case 3.2001f:
            AssignColor(whiteColor);
            break;
            case 3.5f:
            AssignColor(ultraVioletColor);
            break;
        }
    }

    private void AssignColor(Color color)
    {
        ledMat.color = color;
        this.ledColor = color;

        MeshRenderer ledTopRenderer = transform.Find("Exposy_Case").GetComponent<MeshRenderer>();
        MeshRenderer ledBottomRenderer = transform.Find("Flat_Spot").GetComponent<MeshRenderer>();

        if (ledTopRenderer != null && ledBottomRenderer != null)
        {
            ledTopRenderer.material = ledMat;
            ledBottomRenderer.material = ledMat;
        }
    }

    private void SetState(LEDState newState)
    {
        if (currentState == LEDState.Blown) return;

        currentState = newState;

        switch(newState)
        {
            case LEDState.Glowing:
            ApplyGlow();
            break;
            case LEDState.Off:
            ApplyOff();
            break;
            case LEDState.Blown:
            ApplyBlown();
            break;
        }
    }

    private void ApplyOff()
    {
        if(bulbGlowMaterial != null)
        {
            bulbGlowMaterial.DisableKeyword("_EMISSION");
            bulbGlowMaterial.SetColor(EmissionColor, Color.black);
            bulbGlowMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        if(glowLight != null)
        {
            glowLight.enabled = false;
        }

        ledAudioController?.StopLEDHumSound();
    }

    private void ApplyGlow()
    {
        if (bulbGlowMaterial != null)
        {
            bulbGlowMaterial.EnableKeyword("_EMISSION");
            bulbGlowMaterial.SetColor(EmissionColor, ledColor * 2f);
            bulbGlowMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        if (glowLight != null)
        {
            glowLight.enabled = true;
            glowLight.color = ledColor;
            glowLight.intensity = 2f;
        }

        ledAudioController?.PlayLEDHumSound();
    }

    private void ApplyBlown()
    {
        if(blownParticles != null)
        {
            foreach(ParticleSystem effect in blownParticles)
                effect.Play();
        }

        MeshFilter topMeshFilter = transform.Find("Exposy_Case").GetComponent<MeshFilter>();
        MeshFilter bottomMeshFilter = transform.Find("Flat_Spot").GetComponent<MeshFilter>();
        MeshRenderer mr = transform.Find("Exposy_Case").GetComponent<MeshRenderer>();
        MeshRenderer mr2 = transform.Find("Flat_Spot").GetComponent<MeshRenderer>();

        if (topMeshFilter != null && bottomMeshFilter != null)
        {
            topMeshFilter.mesh = ledTopPartBrokenMesh;
            bottomMeshFilter.mesh = ledBottomBrokenPartMesh;
            mr.material = blownMaterial;
            mr2.material = blownMaterial;
        }

        ledAudioController?.StopLEDHumSound();
        ledAudioController?.PlayLEDBlownSound();

        Invoke(nameof(ApplyOff), 0.1f);
    }
}