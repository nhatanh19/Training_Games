using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

public class BusController : MonoBehaviour
{
    [Header("Visual References (Authored on Prefab)")]
    [SerializeField] private GameVisualThemeSO visualTheme;
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer arrowRenderer;
    [SerializeField] private BoxCollider2D busCollider;

    [Header("Arrow Offsets (Side View)")]
    [SerializeField] private Vector3 arrowRightLocalPos = Vector3.zero;
    [SerializeField] private Vector3 arrowLeftLocalPos = Vector3.zero;

    [Header("Bus Properties")]
    [SerializeField] private BusColor busColor;
    [SerializeField] private Direction direction;
    [Range(2, 3)]
    [SerializeField] private int length = 2;
    [SerializeField] private Vector2Int rootGridPosition;

    [Header("Seat Points (Authored on Prefab)")]
    [SerializeField] private List<Transform> seatPoints = new List<Transform>();
    [SerializeField] private List<Transform> parkedSeatPoints = new List<Transform>();

    [Header("Movement Settings")]
    [SerializeField] private float moveSpeed = 13f;
    [SerializeField] private float turnDuration = 0.14f;
    [SerializeField] private float departPulloutDuration = 0.18f;
    [SerializeField] private float departDuration = 0.65f;
    [SerializeField] private float departDelay = 0.22f;
    [SerializeField, Min(0f)] private float parkingApproachOffset = 1.25f;
    [SerializeField, Min(0f)] private float parkingScaleDuration = 0.15f;
    [SerializeField, Min(0f)] private float parkingSettleDuration = 0.06f;

    [Header("Blocked Feedback")]
    [SerializeField, Min(0f)] private float impactClearance = 0.04f;
    [SerializeField, Min(0.01f)] private float impactApproachSpeed = 8f;
    [SerializeField, Min(0.01f)] private float impactReturnDuration = 0.20f;

    [Header("Traffic Queuing (Top-Down)")]
    [SerializeField, Min(0.05f)] private float trafficFollowGap = 0.24f;
    [SerializeField, Min(1f)] private float trafficBrakeRate = 80f;
    [SerializeField, Min(1f)] private float trafficAccelRate = 55f;
    [SerializeField, Min(90f)] private float trafficTurnDegreesPerSec = 720f;
    [SerializeField, Min(0.5f)] private float trafficMaxWaitFailsafe = 2.5f;

    private static readonly List<BusController> ActiveMovingBuses = new List<BusController>();
    private static int _nextTrafficOrder = 1;

    private Vector3 _prefabBaseScale;
    private Vector3 _gridScale;
    private GridManager _gridManager;
    private BusStopSlot _assignedSlot;
    private int _reservedSeatsCount;
    private int _seatedCount;
    private bool _isBusy;
    private bool _isParked;
    private bool _hasCapturedBaseScale;
    private Sequence _movementSequence;
    private BusController _impactBlocker;
    private bool _reservedForImpact;
    private bool _isDrivingToStop;
    private bool _isDepartingMoving;
    private int _trafficLaunchOrder;
    private readonly List<Vector3> _driveWaypoints = new List<Vector3>();
    private int _waypointIndex;
    private float _currentDriveSpeed;
    private Vector3 _currentHeading = Vector3.right;
    private float _blockedWaitTimer;
    private Vector3 _driveTargetPos;
    private Vector3 _driveParkedScale;
    private Quaternion _driveParkedRotation = Quaternion.identity;
    private readonly List<PassengerController> _seatedPassengers = new List<PassengerController>();

    public BusColor Color => busColor;
    public Direction MoveDirection => direction;
    public int Length => length;
    public Vector2Int RootGridPosition => rootGridPosition;
    public List<Transform> SeatPoints => seatPoints;
    public int Capacity => length == 3 ? 3 : 2;
    public bool HasEmptySeat => _reservedSeatsCount < Capacity;
    public bool IsReadyForPassengers { get; private set; }
    public bool IsParkedOrInTransit => _assignedSlot != null || _isBusy;

    private GridManager Grid
    {
        get
        {
            if (_gridManager == null)
            {
                _gridManager = GridManager.Instance != null
                    ? GridManager.Instance
                    : FindObjectOfType<GridManager>();
            }
            return _gridManager;
        }
    }

    private void Awake()
    {
        CaptureBaseScale();
    }

    private void OnDisable()
    {
        _isDrivingToStop = false;
        _isDepartingMoving = false;
        ActiveMovingBuses.Remove(this);
    }

    private void CaptureBaseScale()
    {
        if (_hasCapturedBaseScale) return;
        _prefabBaseScale = transform.localScale == Vector3.zero ? Vector3.one : transform.localScale;
        _gridScale = _prefabBaseScale;
        _hasCapturedBaseScale = true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ApplyGridVisuals();
    }
#endif

    public void Initialize(BusColor color, Direction dir, int len, Vector2Int rootPos, float gridScaleFactor = 1f, GameVisualThemeSO themeOverride = null)
    {
        CaptureBaseScale();
        if (themeOverride != null) visualTheme = themeOverride;

        busColor = color;
        direction = dir;
        length = Mathf.Clamp(len, 2, 3);
        rootGridPosition = rootPos;
        _gridScale = _prefabBaseScale * Mathf.Max(0.1f, gridScaleFactor);
        transform.localScale = _gridScale;
        _isParked = false;
        IsReadyForPassengers = false;
        _reservedSeatsCount = 0;
        _seatedCount = 0;
        _isDrivingToStop = false;
        _isDepartingMoving = false;
        _driveWaypoints.Clear();
        _waypointIndex = 0;
        _currentDriveSpeed = 0f;
        _blockedWaitTimer = 0f;
        ActiveMovingBuses.Remove(this);

        AlignToGrid();
        ApplyGridVisuals();
        RegisterToGrid();
    }

    public void SetColorVisual(BusColor newColor)
    {
        busColor = newColor;
        ApplyGridVisuals();
        transform.DOKill(true);
        transform.localScale = _gridScale;
        transform.DOPunchScale(_gridScale * 0.14f, 0.24f, 2, 0.5f).SetLink(gameObject);
    }

    public void ApplyGridVisuals()
    {
        if (bodyRenderer == null || visualTheme == null) return;

        Sprite gridSprite = visualTheme.GetGridSprite(busColor, length, Direction.Right);
        if (gridSprite != null)
        {
            bodyRenderer.sprite = gridSprite;
            bodyRenderer.color = UnityEngine.Color.white;
        }

        bodyRenderer.flipX = false;
        bodyRenderer.flipY = false;

        int depthOrder = 20 - Mathf.RoundToInt(transform.position.y * 2f);
        bodyRenderer.sortingOrder = Mathf.Clamp(depthOrder, 5, 35);

        if (arrowRenderer != null)
        {
            if (visualTheme.DirectionArrowSprite != null)
            {
                arrowRenderer.sprite = visualTheme.DirectionArrowSprite;
            }
            arrowRenderer.gameObject.SetActive(!_isParked);
            arrowRenderer.flipX = false;
            arrowRenderer.transform.localPosition = arrowRightLocalPos;
            arrowRenderer.transform.localRotation = Quaternion.identity;
            arrowRenderer.sortingOrder = bodyRenderer.sortingOrder + 1;
        }
    }

    private static float DirectionToAngle(Direction dir)
    {
        return dir switch
        {
            Direction.Up => 90f,
            Direction.Left => 180f,
            Direction.Down => 270f,
            _ => 0f
        };
    }

    private Vector3 GetParkedScale()
    {
        float slotScale = _assignedSlot != null ? _assignedSlot.ParkedVehicleScale : 0.56f;
        float lengthMul = length >= 3 ? 0.78f : 1f;
        return _prefabBaseScale * (slotScale * lengthMul);
    }

    private float GetWorldHalfLength()
    {
        float baseHalfLen = length >= 3 ? 1.36f : 0.81f;
        return baseHalfLen * Mathf.Max(0.2f, Mathf.Abs(transform.localScale.x));
    }

    private float GetWorldHalfWidth()
    {
        return 0.47f * Mathf.Max(0.2f, Mathf.Abs(transform.localScale.y));
    }

    public List<Vector2Int> GetOccupiedCells()
    {
        List<Vector2Int> cells = new List<Vector2Int>();
        Vector2Int step = direction.ToVector2Int();
        for (int i = 0; i < length; i++)
        {
            cells.Add(rootGridPosition + step * i);
        }
        return cells;
    }

    public Vector2Int GetHeadCell()
    {
        return rootGridPosition + direction.ToVector2Int() * (length - 1);
    }

    public void AlignToGrid()
    {
        GridManager grid = Grid;
        if (grid == null) return;

        Vector2Int tailPos = rootGridPosition;
        Vector2Int headPos = GetHeadCell();

        Vector3 tailWorld = grid.GridToWorldPosition(tailPos);
        Vector3 headWorld = grid.GridToWorldPosition(headPos);
        transform.position = (tailWorld + headWorld) * 0.5f;

        transform.rotation = Quaternion.Euler(0f, 0f, DirectionToAngle(direction));
        Vector2Int headingVec = direction.ToVector2Int();
        _currentHeading = new Vector3(headingVec.x, headingVec.y, 0f).normalized;
    }

    public void RegisterToGrid()
    {
        GridManager grid = Grid;
        if (grid != null)
        {
            grid.RegisterBus(this, GetOccupiedCells());
        }
    }

    public bool CanExit()
    {
        GridManager grid = Grid;
        if (grid == null) return false;
        return FindPathBlocker() == null;
    }

    private BusController FindPathBlocker()
    {
        GridManager grid = Grid;
        if (grid == null) return null;
        Vector2Int step = direction.ToVector2Int();
        Vector2Int checkPos = GetHeadCell() + step;

        while (grid.IsInsideGrid(checkPos))
        {
            BusController blocker = grid.GetPathBlocker(checkPos);
            if (blocker != null)
            {
                return blocker;
            }
            checkPos += step;
        }
        return null;
    }

    public void OnClicked()
    {
        if (_isBusy || _assignedSlot != null || _reservedForImpact || _isParked) return;
        if (GameInputManager.IsLocked) return;
        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing) return;
        if (UIManager.Instance != null && UIManager.Instance.IsAnyPopupOpen()) return;

        if (BoosterManager.Instance != null && BoosterManager.Instance.IsVipTargeting)
        {
            BoosterManager.Instance.ConfirmVipTarget(this);
            return;
        }

        AudioManager.Instance?.PlayClick();
        HapticManager.Instance?.TriggerLight();

        BusController blocker = FindPathBlocker();
        if (blocker != null)
        {
            PlayBlockedFeedback(blocker);
            return;
        }

        if (Grid == null) return;
        if (BusStopManager.Instance == null || !BusStopManager.Instance.HasAvailableSlot)
        {
            HapticManager.Instance?.TriggerWarning();
            BusStopManager.Instance?.ShowFullFeedback();
            return;
        }

        DriveToBusStop(false);
    }

    public bool SendViaVipBooster()
    {
        if (_isBusy || _assignedSlot != null || _reservedForImpact || _isParked) return false;
        if (BusStopManager.Instance == null || !BusStopManager.Instance.HasAvailableSlot)
        {
            BusStopManager.Instance?.ShowFullFeedback();
            return false;
        }

        DriveToBusStop(true);
        return true;
    }

    private void DriveToBusStop(bool ignoreBlockers)
    {
        _isBusy = true;
        IsReadyForPassengers = false;
        _assignedSlot = BusStopManager.Instance.GetAvailableSlot();
        _assignedSlot.AssignBus(this);
        BusStopManager.Instance.UpdateNearFullWarning();

        if (busCollider != null) busCollider.enabled = false;
        if (arrowRenderer != null) arrowRenderer.gameObject.SetActive(false);

        GridManager grid = Grid;
        if (grid != null)
        {
            grid.UnregisterBus(GetOccupiedCells());
        }

        Vector3 targetPos = _assignedSlot.ParkedVehicleAnchor.position;
        Quaternion targetRot = _assignedSlot.ParkedVehicleAnchor.rotation;
        Vector3 parkedScale = GetParkedScale();
        if (bodyRenderer != null) bodyRenderer.sortingOrder = ignoreBlockers ? 55 : 40;

        if (!ignoreBlockers)
        {
            Sequence startSeq = DOTween.Sequence();
            _movementSequence = startSeq;
            startSeq.Append(transform.DOPunchScale(_gridScale * 0.10f, 0.10f, 2, 0.5f));
            startSeq.AppendCallback(() =>
            {
                VFXManager.Instance?.PlayDust(transform.position, Quaternion.identity);
                AudioManager.Instance?.PlayHonk();
            });
            startSeq.OnComplete(() =>
            {
                _movementSequence = null;
                BeginTrafficDrive(targetPos, parkedScale, targetRot);
            });
            startSeq.SetLink(gameObject);
            return;
        }

        Sequence seq = DOTween.Sequence();
        _movementSequence = seq;
        seq.Append(transform.DOPunchScale(_gridScale * 0.10f, 0.10f, 2, 0.5f));
        seq.AppendCallback(() =>
        {
            VFXManager.Instance?.PlayDust(transform.position, Quaternion.identity);
            AudioManager.Instance?.PlayHonk();
        });

        Sequence driveSeq = BuildVipArcSequence(targetPos, targetRot);
        float driveDuration = driveSeq.Duration();
        float scaleDuration = Mathf.Clamp(parkingScaleDuration, 0f, driveDuration);
        if (scaleDuration > 0f)
        {
            driveSeq.Insert(driveDuration - scaleDuration,
                transform.DOScale(parkedScale, scaleDuration).SetEase(Ease.InOutSine));
        }
        seq.Append(driveSeq);

        seq.AppendCallback(ApplyParkedVisuals);

        if (parkingSettleDuration > 0f)
        {
            Vector3 settlePunch = new Vector3(parkedScale.x * 0.04f, -parkedScale.y * 0.06f, 0f);
            seq.Append(transform.DOPunchScale(settlePunch, parkingSettleDuration, 2, 0.5f));
        }

        seq.OnComplete(CompleteParkingArrival);
    }

    private void CompleteParkingArrival()
    {
        _movementSequence = null;
        _isBusy = false;
        _isParked = true;
        IsReadyForPassengers = true;
        _assignedSlot?.NotifyBusArrived(this);
        HapticManager.Instance?.TriggerLight();
        BusStopManager.Instance?.NotifyBusArrived(this);
    }

    private void BeginTrafficDrive(Vector3 targetPos, Vector3 parkedScale, Quaternion parkedRotation)
    {
        _driveTargetPos = targetPos;
        _driveParkedScale = parkedScale;
        _driveParkedRotation = parkedRotation;
        _driveWaypoints.Clear();
        BuildDriveWaypoints(transform.position, targetPos, _driveWaypoints);
        _waypointIndex = 0;
        _currentDriveSpeed = moveSpeed * 0.35f;
        _blockedWaitTimer = 0f;

        Vector2Int dirVec = direction.ToVector2Int();
        _currentHeading = new Vector3(dirVec.x, dirVec.y, 0f).normalized;
        _trafficLaunchOrder = _nextTrafficOrder++;
        if (!ActiveMovingBuses.Contains(this))
        {
            ActiveMovingBuses.Add(this);
        }
        _isDrivingToStop = true;
    }

    private void BuildDriveWaypoints(Vector3 currentPos, Vector3 targetPos, List<Vector3> waypoints)
    {
        GridManager grid = Grid;
        float rightX = grid != null ? grid.RightLaneX : 3.10f;
        float leftX = grid != null ? grid.LeftLaneX : -3.10f;
        float bottomY = grid != null ? grid.BottomLaneY : -4.30f;
        float baseApproachY = Mathf.Min(targetPos.y - Mathf.Max(0.3f, parkingApproachOffset),
            BusStopManager.Instance != null ? BusStopManager.Instance.ApronExitY : targetPos.y - 1.1f);

        void AddPoint(Vector3 pt)
        {
            Vector3 last = waypoints.Count > 0 ? waypoints[waypoints.Count - 1] : currentPos;
            if ((pt - last).sqrMagnitude > 0.0004f)
            {
                waypoints.Add(pt);
            }
        }

        float ResolveTwoWayApronY(float entryX)
        {
            // Eastbound and westbound apron traffic use offset Y lanes so vehicles never collide head-on.
            return targetPos.x < entryX - 0.05f ? baseApproachY - 0.34f : baseApproachY;
        }

        switch (direction)
        {
            case Direction.Right:
            {
                float approachY = ResolveTwoWayApronY(rightX);
                AddPoint(new Vector3(rightX, currentPos.y, 0f));
                AddPoint(new Vector3(rightX, approachY, 0f));
                AddPoint(new Vector3(targetPos.x, approachY, 0f));
                AddPoint(targetPos);
                break;
            }

            case Direction.Left:
            {
                float approachY = ResolveTwoWayApronY(leftX);
                AddPoint(new Vector3(leftX, currentPos.y, 0f));
                AddPoint(new Vector3(leftX, approachY, 0f));
                AddPoint(new Vector3(targetPos.x, approachY, 0f));
                AddPoint(targetPos);
                break;
            }

            case Direction.Up:
            {
                if (Mathf.Abs(currentPos.x - targetPos.x) < 0.08f)
                {
                    AddPoint(targetPos);
                }
                else
                {
                    float approachY = ResolveTwoWayApronY(currentPos.x);
                    AddPoint(new Vector3(currentPos.x, approachY, 0f));
                    AddPoint(new Vector3(targetPos.x, approachY, 0f));
                    AddPoint(targetPos);
                }
                break;
            }

            case Direction.Down:
            {
                bool goRight = grid != null ? currentPos.x >= grid.transform.position.x : currentPos.x >= 0f;
                float sideX = goRight ? rightX : leftX;
                float approachY = ResolveTwoWayApronY(sideX);
                AddPoint(new Vector3(currentPos.x, bottomY, 0f));
                AddPoint(new Vector3(sideX, bottomY, 0f));
                AddPoint(new Vector3(sideX, approachY, 0f));
                AddPoint(new Vector3(targetPos.x, approachY, 0f));
                AddPoint(targetPos);
                break;
            }
        }

        if (waypoints.Count == 0)
        {
            waypoints.Add(targetPos);
        }
    }

    private void Update()
    {
        if (!_isDrivingToStop) return;
        StepTrafficDrive();
    }

    private void StepTrafficDrive()
    {
        if (_waypointIndex >= _driveWaypoints.Count)
        {
            FinishTrafficDrive();
            return;
        }

        Vector3 wp = _driveWaypoints[_waypointIndex];
        Vector3 toWp = wp - transform.position;
        float dist = toWp.magnitude;
        while (dist < 0.02f && _waypointIndex < _driveWaypoints.Count - 1)
        {
            _waypointIndex++;
            wp = _driveWaypoints[_waypointIndex];
            toWp = wp - transform.position;
            dist = toWp.magnitude;
        }

        if (dist > 0.0001f)
        {
            _currentHeading = toWp / dist;
        }

        float dt = Time.deltaTime;
        bool blocked = IsBlockedByTrafficAhead(_currentHeading);
        if (blocked && _blockedWaitTimer < trafficMaxWaitFailsafe)
        {
            _blockedWaitTimer += dt;
            _currentDriveSpeed = Mathf.MoveTowards(_currentDriveSpeed, 0f, trafficBrakeRate * dt);
        }
        else
        {
            if (!blocked) _blockedWaitTimer = 0f;
            _currentDriveSpeed = Mathf.MoveTowards(_currentDriveSpeed, moveSpeed, trafficAccelRate * dt);
        }

        float remainingStep = _currentDriveSpeed * dt;
        while (remainingStep > 0.0001f && _waypointIndex < _driveWaypoints.Count)
        {
            Vector3 target = _driveWaypoints[_waypointIndex];
            Vector3 delta = target - transform.position;
            float segDist = delta.magnitude;
            if (segDist <= remainingStep)
            {
                transform.position = target;
                remainingStep -= segDist;
                _waypointIndex++;
                if (_waypointIndex < _driveWaypoints.Count)
                {
                    Vector3 nextDelta = _driveWaypoints[_waypointIndex] - transform.position;
                    if (nextDelta.sqrMagnitude > 0.0001f)
                    {
                        _currentHeading = nextDelta.normalized;
                    }
                }
            }
            else
            {
                _currentHeading = delta / segDist;
                transform.position += _currentHeading * remainingStep;
                remainingStep = 0f;
            }
        }

        bool isFinalApproach = _waypointIndex >= _driveWaypoints.Count - 1 &&
                               Vector3.Distance(transform.position, _driveTargetPos) <= 0.95f;
        Quaternion desiredRot = isFinalApproach
            ? _driveParkedRotation
            : Quaternion.Euler(0f, 0f, Mathf.Atan2(_currentHeading.y, _currentHeading.x) * Mathf.Rad2Deg);

        transform.rotation = Quaternion.RotateTowards(transform.rotation, desiredRot, trafficTurnDegreesPerSec * dt);

        if (isFinalApproach)
        {
            float distLeft = Vector3.Distance(transform.position, _driveTargetPos);
            float t = Mathf.Clamp01(1f - distLeft / 0.95f);
            transform.localScale = Vector3.Lerp(transform.localScale, _driveParkedScale, Mathf.Max(t, dt * 12f));
        }

        if (_waypointIndex >= _driveWaypoints.Count)
        {
            FinishTrafficDrive();
        }
    }

    private bool IsBlockedByTrafficAhead(Vector3 heading)
    {
        if (ActiveMovingBuses.Count <= 1) return false;

        Vector3 right = new Vector3(-heading.y, heading.x, 0f);
        float myHalfLen = GetWorldHalfLength();
        float myHalfWid = GetWorldHalfWidth();

        for (int i = 0; i < ActiveMovingBuses.Count; i++)
        {
            BusController other = ActiveMovingBuses[i];
            if (other == null || other == this || !other.gameObject.activeInHierarchy) continue;

            Vector3 toOther = other.transform.position - transform.position;
            float forwardDist = Vector3.Dot(toOther, heading);
            if (forwardDist < -0.15f) continue;

            float lateralDist = Mathf.Abs(Vector3.Dot(toOther, right));
            float combinedLen = myHalfLen + other.GetWorldHalfLength();
            float combinedWid = myHalfWid + other.GetWorldHalfWidth();
            float headingDot = Vector3.Dot(heading, other._currentHeading);

            if (headingDot > 0.45f)
            {
                if (forwardDist > 0.01f &&
                    forwardDist < combinedLen + trafficFollowGap &&
                    lateralDist < combinedWid + 0.12f)
                {
                    return true;
                }
            }
            else if (headingDot >= -0.45f)
            {
                if ((other._isDepartingMoving || other._trafficLaunchOrder < _trafficLaunchOrder) &&
                    forwardDist < combinedLen + trafficFollowGap + 0.22f &&
                    lateralDist < combinedWid + 0.25f)
                {
                    return true;
                }
            }
            else
            {
                if (other._trafficLaunchOrder < _trafficLaunchOrder &&
                    forwardDist > 0.05f &&
                    forwardDist < combinedLen + 0.15f &&
                    lateralDist < combinedWid)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void FinishTrafficDrive()
    {
        _isDrivingToStop = false;
        ActiveMovingBuses.Remove(this);
        transform.position = _driveTargetPos;
        ApplyParkedVisuals();

        if (parkingSettleDuration > 0f)
        {
            Vector3 settlePunch = new Vector3(_driveParkedScale.x * 0.04f, -_driveParkedScale.y * 0.06f, 0f);
            _movementSequence = DOTween.Sequence().SetLink(gameObject);
            _movementSequence.Append(transform.DOPunchScale(settlePunch, parkingSettleDuration, 2, 0.5f));
            _movementSequence.OnComplete(CompleteParkingArrival);
        }
        else
        {
            CompleteParkingArrival();
        }
    }

    private void ApplyParkedVisuals()
    {
        if (_assignedSlot == null) return;

        transform.rotation = _assignedSlot.ParkedVehicleAnchor.rotation;
        transform.localScale = GetParkedScale();

        if (bodyRenderer != null && visualTheme != null)
        {
            Sprite topSprite = visualTheme.GetGridSprite(busColor, length, Direction.Right);
            if (topSprite != null)
            {
                bodyRenderer.sprite = topSprite;
            }
            bodyRenderer.flipX = false;
            bodyRenderer.flipY = false;
            bodyRenderer.sortingOrder = 42;
        }
    }

    private Sequence BuildVipArcSequence(Vector3 targetPos, Quaternion targetRot)
    {
        Sequence seq = DOTween.Sequence();
        Vector3 start = transform.position;
        Vector3 mid = (start + targetPos) * 0.5f + new Vector3(0f, 0.9f, 0f);
        float dist = Vector3.Distance(start, targetPos);
        float duration = Mathf.Clamp(dist / Mathf.Max(0.01f, moveSpeed * 1.15f), 0.25f, 0.55f);

        Vector3[] path = { start, mid, targetPos };
        seq.Append(transform.DOPath(path, duration, PathType.CatmullRom).SetEase(Ease.InOutCubic));
        seq.Join(transform.DORotateQuaternion(targetRot, Mathf.Min(duration, 0.22f)));
        seq.SetLink(gameObject);
        return seq;
    }

    public bool TryReserveNextSeat(out Transform seatPoint)
    {
        seatPoint = null;
        if (!HasEmptySeat) return false;

        List<Transform> activeList = (_isParked && parkedSeatPoints != null && parkedSeatPoints.Count >= Capacity)
            ? parkedSeatPoints
            : seatPoints;

        if (activeList == null || _reservedSeatsCount >= activeList.Count)
        {
            Debug.LogError($"[BusController] Not enough seat points on {name}; expected {Capacity}.", this);
            return false;
        }

        Transform seat = activeList[_reservedSeatsCount];
        if (seat == null || !seat.gameObject.activeInHierarchy)
        {
            Debug.LogError($"[BusController] Seat {_reservedSeatsCount} is missing or inactive on {name}.", this);
            return false;
        }

        _reservedSeatsCount++;
        seatPoint = seat;
        return true;
    }

    public void OnPassengerSeated(PassengerController passenger)
    {
        if (passenger != null)
        {
            _seatedPassengers.Add(passenger);
        }

        _seatedCount++;
        if (_seatedCount >= Capacity)
        {
            DepartFromStop();
        }
    }

    private void DepartFromStop()
    {
        _isBusy = true;
        IsReadyForPassengers = false;

        Vector3 parkedScale = transform.localScale;
        Vector3 exitPoint = BusStopManager.Instance != null
            ? BusStopManager.Instance.GetExitPoint(_assignedSlot)
            : transform.position + new Vector3(7f, -1f, 0f);

        float apronY = BusStopManager.Instance != null
            ? BusStopManager.Instance.ApronExitY
            : transform.position.y - 1.15f;

        bool exitLeft = exitPoint.x < transform.position.x;
        Vector3 apronPoint = new Vector3(transform.position.x + (exitLeft ? -0.45f : 0.45f), apronY, 0f);

        Sequence seq = DOTween.Sequence();
        _movementSequence = seq;

        Vector3 departPunch = new Vector3(-parkedScale.x * 0.05f, parkedScale.y * 0.08f, 0f);
        seq.Append(transform.DOPunchScale(departPunch, Mathf.Max(0.05f, departDelay), 2, 0.5f));
        seq.AppendCallback(() =>
        {
            CameraShakeManager.Instance?.ShakeLight();
            VFXManager.Instance?.PlayDust(transform.position, Quaternion.identity);
            AudioManager.Instance?.PlayEngine();
            HapticManager.Instance?.TriggerSuccess();

            if (bodyRenderer != null && visualTheme != null)
            {
                Sprite topSp = visualTheme.GetGridSprite(busColor, length, Direction.Right);
                if (topSp != null) bodyRenderer.sprite = topSp;
                bodyRenderer.flipX = false;
                bodyRenderer.flipY = false;
            }

            _isDepartingMoving = true;
            _trafficLaunchOrder = _nextTrafficOrder++;
            _currentHeading = exitLeft ? Vector3.left : Vector3.right;
            if (!ActiveMovingBuses.Contains(this))
            {
                ActiveMovingBuses.Add(this);
            }
        });

        seq.Append(transform.DOMove(apronPoint, Mathf.Max(0.05f, departPulloutDuration)).SetEase(Ease.InSine));
        seq.Join(transform.DORotate(new Vector3(0f, 0f, exitLeft ? 180f : 0f), Mathf.Max(0.08f, departPulloutDuration)).SetEase(Ease.OutSine));
        seq.Join(DOVirtual.Float(0f, 1f, Mathf.Max(0.08f, departPulloutDuration), _ =>
        {
            foreach (var p in _seatedPassengers)
            {
                if (p != null) p.transform.rotation = Quaternion.identity;
            }
        }));
        seq.Append(transform.DOMove(new Vector3(exitPoint.x, apronY, 0f), Mathf.Max(0.15f, departDuration)).SetEase(Ease.InQuad));
        seq.OnComplete(() =>
        {
            _movementSequence = null;
            _isDepartingMoving = false;
            ActiveMovingBuses.Remove(this);
            if (_assignedSlot != null)
            {
                _assignedSlot.ClearSlot();
                _assignedSlot = null;
            }

            foreach (var p in _seatedPassengers)
            {
                if (p != null)
                {
                    GamePoolManager.Instance.ReleasePassenger(p);
                }
            }
            _seatedPassengers.Clear();

            GamePoolManager.Instance.ReleaseBus(this);

            BusStopManager.Instance?.UpdateNearFullWarning();
            BusStopManager.Instance?.NotifyBusDeparted();
            LevelLoader.Instance?.RemoveSpawnedBus(this);

            if (PassengerQueueManager.Instance != null)
            {
                PassengerQueueManager.Instance.TryBoardNextPassenger();
            }
        });
    }

    private void PlayBlockedFeedback(BusController blocker)
    {
        if (blocker == null || blocker._isBusy || blocker._reservedForImpact ||
            blocker._assignedSlot != null || Grid == null) return;

        Collider2D ownCollider = busCollider != null ? busCollider : GetComponent<Collider2D>();
        Collider2D blockerCollider = blocker.busCollider != null ? blocker.busCollider : blocker.GetComponent<Collider2D>();
        if (ownCollider == null || blockerCollider == null ||
            !ownCollider.enabled || !blockerCollider.enabled) return;
        if (!Grid.ReserveImpactPath(this, blocker)) return;

        blocker._reservedForImpact = true;
        _impactBlocker = blocker;
        _isBusy = true;
        Vector2Int step = direction.ToVector2Int();
        Vector3 moveDirection = new Vector3(step.x, step.y, 0f);
        Bounds ownBounds = ownCollider.bounds;
        Bounds blockerBounds = blockerCollider.bounds;
        float ownExtent = Mathf.Abs(step.x) * ownBounds.extents.x + Mathf.Abs(step.y) * ownBounds.extents.y;
        float blockerExtent = Mathf.Abs(step.x) * blockerBounds.extents.x + Mathf.Abs(step.y) * blockerBounds.extents.y;
        float gap = Vector3.Dot(blockerBounds.center - ownBounds.center, moveDirection) - ownExtent - blockerExtent;
        float distance = Mathf.Max(0f, gap - Mathf.Max(0f, impactClearance));
        Vector3 startPosition = transform.position;
        Vector3 impactPosition = startPosition + moveDirection * distance;
        Vector3 hitPoint = ownBounds.center + moveDirection * (ownExtent + distance);

        Sequence seq = DOTween.Sequence();
        _movementSequence = seq;
        if (distance > 0.001f)
        {
            seq.Append(transform.DOMove(impactPosition, distance / Mathf.Max(0.01f, impactApproachSpeed))
                .SetEase(Ease.OutQuad));
        }
        seq.AppendCallback(() =>
        {
            VFXManager.Instance?.PlayHitSpark(hitPoint);
            AudioManager.Instance?.PlayCrash();
            HapticManager.Instance?.TriggerWarning();
        });
        if (distance > 0.001f)
        {
            seq.Append(transform.DOMove(startPosition, Mathf.Max(0.01f, impactReturnDuration)).SetEase(Ease.OutQuad));
        }
        else
        {
            seq.Append(transform.DOPunchScale(_gridScale * 0.06f, 0.15f, 2, 0.5f));
        }
        seq.OnComplete(() =>
        {
            _movementSequence = null;
            _isBusy = false;
            ReleaseImpactReservation();
            if (GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing)
                GameManager.Instance.TriggerStatusCheck();
        });
    }

    private void ReleaseImpactReservation()
    {
        if (_impactBlocker != null) _impactBlocker._reservedForImpact = false;
        _impactBlocker = null;
        if (_gridManager != null) _gridManager.ReleaseImpactPath(this);
    }

    public void ResetBus()
    {
        CaptureBaseScale();
        _movementSequence?.Kill();
        _movementSequence = null;
        _isDrivingToStop = false;
        _isDepartingMoving = false;
        _driveWaypoints.Clear();
        _waypointIndex = 0;
        _currentDriveSpeed = 0f;
        _blockedWaitTimer = 0f;
        ActiveMovingBuses.Remove(this);
        transform.DOKill();
        ReleaseImpactReservation();
        _reservedForImpact = false;
        _isBusy = false;
        _isParked = false;
        IsReadyForPassengers = false;
        _reservedSeatsCount = 0;
        _seatedCount = 0;

        if (busCollider != null) busCollider.enabled = true;
        if (bodyRenderer != null)
        {
            bodyRenderer.flipX = false;
            bodyRenderer.flipY = false;
        }
        if (arrowRenderer != null)
        {
            arrowRenderer.gameObject.SetActive(true);
            arrowRenderer.flipX = false;
        }

        if (_assignedSlot != null)
        {
            _assignedSlot.ClearSlot();
            _assignedSlot = null;
        }

        transform.localScale = _prefabBaseScale;
        transform.rotation = Quaternion.identity;

        foreach (var p in _seatedPassengers)
        {
            if (p != null)
            {
                GamePoolManager.Instance.ReleasePassenger(p);
            }
        }
        _seatedPassengers.Clear();

        ReleaseRemainingSeatedChildren(seatPoints);
        ReleaseRemainingSeatedChildren(parkedSeatPoints);
    }

    private static void ReleaseRemainingSeatedChildren(List<Transform> points)
    {
        if (points == null) return;
        foreach (var seat in points)
        {
            if (seat == null) continue;
            for (int i = seat.childCount - 1; i >= 0; i--)
            {
                PassengerController p = seat.GetChild(i).GetComponent<PassengerController>();
                if (p != null)
                {
                    GamePoolManager.Instance.ReleasePassenger(p);
                }
            }
        }
    }
}
